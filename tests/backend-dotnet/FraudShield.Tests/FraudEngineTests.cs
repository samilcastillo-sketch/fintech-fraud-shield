using FraudShield.Api.Contracts;
using FraudShield.Api.Data;
using FraudShield.Api.Domain;
using FraudShield.Api.Hubs;
using FraudShield.Api.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FraudShield.Tests;

public class FraudEngineTests
{
    private sealed class FakeMlClient(MlPredictResponse? response, bool fallback) : IMlScoringClient
    {
        public Task<(MlPredictResponse? Prediction, bool FallbackUsed)> PredictAsync(
            MlPredictRequest request, CancellationToken ct = default)
            => Task.FromResult((response, fallback));

        public Task<MlHealthResponse?> GetHealthAsync(CancellationToken ct = default)
            => Task.FromResult<MlHealthResponse?>(null);
    }

    private sealed class NoopHubContext : IHubContext<FraudHub>
    {
        private sealed class NoopClients : IHubClients
        {
            private sealed class NoopProxy : IClientProxy
            {
                public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
                    => Task.CompletedTask;
            }
            private static readonly IClientProxy Proxy = new NoopProxy();
            public IClientProxy All => Proxy;
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;
            public IClientProxy Client(string connectionId) => Proxy;
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;
            public IClientProxy Group(string groupName) => Proxy;
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;
            public IClientProxy User(string userId) => Proxy;
            public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
        }

        public IHubClients Clients { get; } = new NoopClients();
        public IGroupManager Groups => throw new NotImplementedException();
    }

    private static FraudDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<FraudDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new FraudDbContext(opts);
        FraudDbContext.SeedAsync(db).GetAwaiter().GetResult();
        return db;
    }

    [Fact]
    public void RulesEngine_FlagsHighVelocityAndImpossibleTravel()
    {
        using var db = CreateInMemoryDb();
        var engine = new FraudRulesEngine();
        var rules = db.FraudRules.ToList();

        var tx = new EvaluateTransactionRequest
        {
            Amount = 6200,
            IsInternational = true,
            DistanceFromHomeKm = 4800,
            TxVelocity1h = 9,
            FailedAttempts24h = 0,
            MerchantRiskScore = 0.4,
            DeviceTrustScore = 0.8,
        };

        var result = engine.Evaluate(tx, rules);

        Assert.True(result.RiskBoost >= 0.5);
        Assert.Contains("High Value Transfer", result.TriggeredRules);
        Assert.Contains("Card Testing / Velocity Spike", result.TriggeredRules);
        Assert.Contains("Impossible Geo Distance", result.TriggeredRules);
    }

    [Fact]
    public async Task EvaluationService_CombinesMlAndRules_AndSupportsAnalystReview()
    {
        using var db = CreateInMemoryDb();
        var mlResp = new MlPredictResponse(
            TransactionId: "TX-1",
            RiskScore: 0.72,
            RiskLevel: "HIGH",
            Decision: "BLOCK",
            ModelVersion: "gbdt-test",
            InferenceMs: 2.1,
            Explanations:
            [
                new MlRiskFactor("tx_velocity_1h", "High 1h velocity", 0.85, "10 tx/h")
            ]
        );

        var svc = new TransactionEvaluationService(
            db,
            new FakeMlClient(mlResp, fallback: false),
            new FraudRulesEngine(),
            new NoopHubContext());

        var evaluated = await svc.EvaluateAsync(new EvaluateTransactionRequest
        {
            AccountId = "ACC-777",
            CardholderName = "Elena",
            MerchantName = "CryptoVault",
            Amount = 1500,
            TxVelocity1h = 10,
            IsInternational = true,
            DistanceFromHomeKm = 3500,
        });

        Assert.Equal("BLOCK", evaluated.Decision);
        Assert.False(evaluated.MlFallbackUsed);
        Assert.True(evaluated.HybridRiskScore >= 0.65);

        var reviewed = await svc.ReviewAsync(
            evaluated.Id,
            new AnalystReviewRequest { Decision = "APPROVE", Notes = "Confirmed with cardholder" },
            "admin@fraudshield.local");

        Assert.NotNull(reviewed);
        Assert.Equal("APPROVE", reviewed!.Decision);
        Assert.Equal("MANUALLY_APPROVED", reviewed.ReviewStatus);
        Assert.Equal(2, await db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task EvaluationService_FallsBackGracefully_WhenMlOffline()
    {
        using var db = CreateInMemoryDb();
        var svc = new TransactionEvaluationService(
            db,
            new FakeMlClient(null, fallback: true),
            new FraudRulesEngine(),
            new NoopHubContext());

        var evaluated = await svc.EvaluateAsync(new EvaluateTransactionRequest
        {
            Amount = 45,
            TxVelocity1h = 1,
            DeviceTrustScore = 0.95,
        });

        Assert.True(evaluated.MlFallbackUsed);
        Assert.Equal("rules-fallback-v1", evaluated.ModelVersion);
        Assert.Equal("APPROVE", evaluated.Decision);
    }
}
