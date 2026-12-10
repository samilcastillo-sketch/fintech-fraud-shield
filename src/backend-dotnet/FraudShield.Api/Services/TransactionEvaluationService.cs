using System.Diagnostics;
using System.Text.Json;
using FraudShield.Api.Contracts;
using FraudShield.Api.Data;
using FraudShield.Api.Domain;
using FraudShield.Api.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Services;

public interface ITransactionEvaluationService
{
    Task<TransactionDto> EvaluateAsync(EvaluateTransactionRequest request, string actor = "gateway", CancellationToken ct = default);
    Task<TransactionDto?> ReviewAsync(Guid id, AnalystReviewRequest review, string analyst, CancellationToken ct = default);
    Task<DashboardMetricsDto> GetMetricsAsync(CancellationToken ct = default);
}

public class TransactionEvaluationService(
    FraudDbContext db,
    IMlScoringClient mlClient,
    IFraudRulesEngine rulesEngine,
    IHubContext<FraudHub> hubContext) : ITransactionEvaluationService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<TransactionDto> EvaluateAsync(
        EvaluateTransactionRequest request,
        string actor = "gateway",
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var txId = Guid.NewGuid();
        var externalTxId = $"TX-{DateTime.UtcNow:HHmmss}-{txId.ToString()[..6].ToUpperInvariant()}";
        var hour = request.HourOfDay ?? DateTime.UtcNow.Hour;

        var mlRequest = new MlPredictRequest(
            TransactionId: externalTxId,
            Amount: (double)request.Amount,
            HourOfDay: hour,
            IsInternational: request.IsInternational,
            DistanceFromHomeKm: request.DistanceFromHomeKm,
            TxVelocity1h: request.TxVelocity1h,
            AvgAmountRatio: request.AvgAmountRatio,
            MerchantRiskScore: request.MerchantRiskScore,
            DeviceTrustScore: request.DeviceTrustScore,
            IsNewDevice: request.IsNewDevice,
            FailedAttempts24h: request.FailedAttempts24h
        );

        var rules = await db.FraudRules.AsNoTracking().ToListAsync(ct);
        var ruleResult = rulesEngine.Evaluate(request, rules);

        var (mlResult, fallbackUsed) = await mlClient.PredictAsync(mlRequest, ct);

        double mlScore = mlResult?.RiskScore ?? EstimateFallbackScore(request);
        string modelVersion = mlResult?.ModelVersion ?? "rules-fallback-v1";

        // Hybrid risk combines ML probability with deterministic rule boost
        double hybridScore = ruleResult.ForceBlock
            ? Math.Max(0.92, Math.Min(1.0, mlScore + ruleResult.RiskBoost))
            : Math.Min(1.0, (mlScore * 0.82) + ruleResult.RiskBoost);

        hybridScore = Math.Round(hybridScore, 4);

        var (riskLevel, decision, reviewStatus) = ClassifyDecision(hybridScore, ruleResult.ForceBlock);

        var combinedExplanations = new List<RiskFactorDto>();
        if (mlResult is not null)
        {
            combinedExplanations.AddRange(mlResult.Explanations.Select(e =>
                new RiskFactorDto(e.Feature, e.Label, e.Impact, e.Value)));
        }
        foreach (var re in ruleResult.RuleExplanations)
        {
            if (combinedExplanations.All(x => x.Feature != re.Feature))
            {
                combinedExplanations.Add(re);
            }
        }
        if (combinedExplanations.Count == 0)
        {
            combinedExplanations.Add(new RiskFactorDto(
                "baseline",
                "Normal transaction behavior",
                0.05,
                $"{request.Amount:C2}"
            ));
        }

        sw.Stop();

        var entity = new TransactionRecord
        {
            Id = txId,
            ExternalTxId = externalTxId,
            AccountId = request.AccountId,
            CardholderName = request.CardholderName,
            MerchantName = request.MerchantName,
            MerchantCategory = request.MerchantCategory,
            CountryCode = request.CountryCode.ToUpperInvariant(),
            Currency = request.Currency.ToUpperInvariant(),
            Amount = request.Amount,
            HourOfDay = hour,
            IsInternational = request.IsInternational,
            DistanceFromHomeKm = request.DistanceFromHomeKm,
            TxVelocity1h = request.TxVelocity1h,
            AvgAmountRatio = request.AvgAmountRatio,
            MerchantRiskScore = request.MerchantRiskScore,
            DeviceTrustScore = request.DeviceTrustScore,
            IsNewDevice = request.IsNewDevice,
            FailedAttempts24h = request.FailedAttempts24h,
            MlRiskScore = Math.Round(mlScore, 4),
            RuleRiskBoost = ruleResult.RiskBoost,
            HybridRiskScore = hybridScore,
            RiskLevel = riskLevel,
            Decision = decision,
            ReviewStatus = reviewStatus,
            ModelVersion = modelVersion,
            MlFallbackUsed = fallbackUsed,
            ProcessingMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2),
            TriggeredRulesJson = JsonSerializer.Serialize(ruleResult.TriggeredRules, JsonOpts),
            ExplanationsJson = JsonSerializer.Serialize(combinedExplanations.Take(6).ToList(), JsonOpts),
            CreatedAt = DateTimeOffset.UtcNow,
        };

        db.Transactions.Add(entity);
        db.AuditLogs.Add(new AuditLogEntry
        {
            TransactionId = entity.Id,
            Action = $"EVALUATED:{decision}",
            Actor = actor,
            Details = $"Hybrid={hybridScore:P1} (ML={mlScore:P1}, Rules=+{ruleResult.RiskBoost:P0}), Level={riskLevel}",
        });

        await db.SaveChangesAsync(ct);

        var dto = MapToDto(entity);
        await hubContext.Clients.All.SendAsync("TransactionEvaluated", dto, ct);

        if (riskLevel is "HIGH" or "CRITICAL")
        {
            await hubContext.Clients.All.SendAsync("AlertTriggered", dto, ct);
        }

        return dto;
    }

    public async Task<TransactionDto?> ReviewAsync(
        Guid id,
        AnalystReviewRequest review,
        string analyst,
        CancellationToken ct = default)
    {
        var entity = await db.Transactions.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null) return null;

        entity.Decision = review.Decision;
        entity.ReviewStatus = review.Decision == "APPROVE" ? "MANUALLY_APPROVED" : "MANUALLY_BLOCKED";
        entity.ReviewedBy = analyst;
        entity.ReviewNotes = review.Notes;
        entity.ReviewedAt = DateTimeOffset.UtcNow;

        db.AuditLogs.Add(new AuditLogEntry
        {
            TransactionId = entity.Id,
            Action = $"ANALYST_REVIEW:{review.Decision}",
            Actor = analyst,
            Details = string.IsNullOrWhiteSpace(review.Notes)
                ? $"Analyst marked transaction as {review.Decision}."
                : review.Notes!,
        });

        await db.SaveChangesAsync(ct);

        var dto = MapToDto(entity);
        await hubContext.Clients.All.SendAsync("TransactionReviewed", dto, ct);
        return dto;
    }

    public async Task<DashboardMetricsDto> GetMetricsAsync(CancellationToken ct = default)
    {
        var all = await db.Transactions.AsNoTracking().ToListAsync(ct);
        int total = all.Count;
        int approved = all.Count(x => x.Decision == "APPROVE");
        int review = all.Count(x => x.Decision == "REVIEW");
        int blocked = all.Count(x => x.Decision == "BLOCK");
        decimal totalVol = all.Sum(x => x.Amount);
        decimal blockedVol = all.Where(x => x.Decision == "BLOCK").Sum(x => x.Amount);
        double avgMs = total > 0 ? Math.Round(all.Average(x => x.ProcessingMs), 2) : 0;
        double fraudRate = total > 0 ? Math.Round((double)blocked / total * 100.0, 2) : 0;
        int fallbacks = all.Count(x => x.MlFallbackUsed);

        var dist = new Dictionary<string, int>
        {
            ["LOW"] = all.Count(x => x.RiskLevel == "LOW"),
            ["MEDIUM"] = all.Count(x => x.RiskLevel == "MEDIUM"),
            ["HIGH"] = all.Count(x => x.RiskLevel == "HIGH"),
            ["CRITICAL"] = all.Count(x => x.RiskLevel == "CRITICAL"),
        };

        return new DashboardMetricsDto(
            TotalTransactions: total,
            ApprovedCount: approved,
            ReviewPendingCount: review,
            BlockedCount: blocked,
            TotalVolumeUsd: totalVol,
            BlockedVolumeUsd: blockedVol,
            FraudRatePercent: fraudRate,
            AverageProcessingMs: avgMs,
            FallbackCount: fallbacks,
            RiskDistribution: dist
        );
    }

    public static TransactionDto MapToDto(TransactionRecord e)
    {
        var rules = JsonSerializer.Deserialize<List<string>>(e.TriggeredRulesJson, JsonOpts) ?? [];
        var explanations = JsonSerializer.Deserialize<List<RiskFactorDto>>(e.ExplanationsJson, JsonOpts) ?? [];

        return new TransactionDto(
            e.Id,
            e.ExternalTxId,
            e.AccountId,
            e.CardholderName,
            e.MerchantName,
            e.MerchantCategory,
            e.CountryCode,
            e.Currency,
            e.Amount,
            e.HourOfDay,
            e.IsInternational,
            e.DistanceFromHomeKm,
            e.TxVelocity1h,
            e.AvgAmountRatio,
            e.MerchantRiskScore,
            e.DeviceTrustScore,
            e.IsNewDevice,
            e.FailedAttempts24h,
            e.MlRiskScore,
            e.RuleRiskBoost,
            e.HybridRiskScore,
            e.RiskLevel,
            e.Decision,
            e.ReviewStatus,
            e.ModelVersion,
            e.MlFallbackUsed,
            e.ProcessingMs,
            rules,
            explanations,
            e.ReviewedBy,
            e.ReviewNotes,
            e.CreatedAt,
            e.ReviewedAt
        );
    }

    private static (string RiskLevel, string Decision, string ReviewStatus) ClassifyDecision(double score, bool forceBlock)
    {
        if (forceBlock || score >= 0.85) return ("CRITICAL", "BLOCK", "AUTO_BLOCKED");
        if (score >= 0.65) return ("HIGH", "BLOCK", "AUTO_BLOCKED");
        if (score >= 0.38) return ("MEDIUM", "REVIEW", "PENDING_REVIEW");
        return ("LOW", "APPROVE", "AUTO_RESOLVED");
    }

    private static double EstimateFallbackScore(EvaluateTransactionRequest tx)
    {
        double score = 0.08;
        if (tx.IsInternational) score += 0.14;
        if (tx.DistanceFromHomeKm > 1500) score += 0.18;
        if (tx.TxVelocity1h >= 5) score += 0.22;
        if (tx.AvgAmountRatio >= 3.5) score += 0.18;
        if (tx.IsNewDevice) score += 0.12;
        if (tx.FailedAttempts24h >= 3) score += 0.18;
        score += tx.MerchantRiskScore * 0.2;
        score += (1.0 - tx.DeviceTrustScore) * 0.15;
        return Math.Round(Math.Min(0.99, score), 4);
    }
}
