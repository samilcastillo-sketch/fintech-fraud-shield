using FraudShield.Api.Contracts;
using FraudShield.Api.Domain;

namespace FraudShield.Api.Services;

public sealed record RuleEvaluationResult(
    double RiskBoost,
    bool ForceBlock,
    IReadOnlyList<string> TriggeredRules,
    IReadOnlyList<RiskFactorDto> RuleExplanations
);

public interface IFraudRulesEngine
{
    RuleEvaluationResult Evaluate(EvaluateTransactionRequest tx, IEnumerable<FraudRule> activeRules);
}

public class FraudRulesEngine : IFraudRulesEngine
{
    public RuleEvaluationResult Evaluate(EvaluateTransactionRequest tx, IEnumerable<FraudRule> activeRules)
    {
        var triggered = new List<string>();
        var explanations = new List<RiskFactorDto>();
        double totalBoost = 0.0;
        bool forceBlock = false;

        foreach (var rule in activeRules.Where(r => r.IsEnabled))
        {
            bool hit = rule.Code switch
            {
                "HIGH_AMOUNT" => (double)tx.Amount >= rule.Threshold,
                "VELOCITY_SPIKE" => tx.TxVelocity1h >= rule.Threshold,
                "IMPOSSIBLE_TRAVEL" => tx.IsInternational && tx.DistanceFromHomeKm >= rule.Threshold,
                "FAILED_ATTEMPTS_LOCK" => tx.FailedAttempts24h >= rule.Threshold,
                "HIGH_RISK_MERCHANT" => tx.MerchantRiskScore >= rule.Threshold,
                _ => false,
            };

            if (!hit) continue;

            triggered.Add(rule.Name);
            totalBoost += rule.RiskBoost;
            if (rule.ForceBlock) forceBlock = true;

            explanations.Add(new RiskFactorDto(
                Feature: $"rule:{rule.Code}",
                Label: $"Rule hit: {rule.Name}",
                Impact: Math.Round(Math.Min(1.0, rule.RiskBoost * 2.2), 3),
                Value: rule.ForceBlock ? "FORCE BLOCK" : $"+{rule.RiskBoost:P0} risk"
            ));
        }

        if (tx.IsNewDevice && tx.DeviceTrustScore < 0.35)
        {
            totalBoost += 0.12;
            triggered.Add("Untrusted New Device");
        }

        return new RuleEvaluationResult(
            RiskBoost: Math.Round(Math.Min(0.65, totalBoost), 4),
            ForceBlock: forceBlock,
            TriggeredRules: triggered,
            RuleExplanations: explanations
        );
    }
}
