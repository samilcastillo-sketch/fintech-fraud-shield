using FraudShield.Api.Contracts;

namespace FraudShield.Api.Services;

public class TransactionSimulatorService(
    IServiceScopeFactory scopeFactory,
    ILogger<TransactionSimulatorService> logger) : BackgroundService
{
    private volatile bool _isRunning;
    private volatile string _mode = "mixed";
    private readonly Random _rng = new();

    private static readonly string[] Names =
    [
        "Sofia Navarro", "Carlos Mendez", "Elena Rostova", "Liam O'Connor",
        "Mateo Silva", "Amina Patel", "Lucas Weber", "Hana Takahashi"
    ];

    private static readonly (string Name, string Category, double Risk)[] LegitMerchants =
    [
        ("Whole Foods Market", "groceries", 0.08),
        ("Shell Fuel Station", "fuel", 0.12),
        ("Amazon Marketplace", "ecommerce", 0.18),
        ("Spotify Digital", "subscription", 0.06),
        ("Delta Air Lines", "travel", 0.22),
        ("Apple Store Online", "electronics", 0.25),
    ];

    private static readonly (string Name, string Category, double Risk, string Country)[] RiskyMerchants =
    [
        ("CryptoVault Instant", "crypto_exchange", 0.89, "RU"),
        ("Luxury Watches Direct", "luxury", 0.78, "NG"),
        ("FastGiftCards Global", "digital_goods", 0.86, "RO"),
        ("Offshore Gaming Hub", "gambling", 0.92, "CY"),
    ];

    public bool IsRunning => _isRunning;
    public string Mode => _mode;

    public void SetRunning(bool running, string? mode = null)
    {
        _isRunning = running;
        if (!string.IsNullOrWhiteSpace(mode))
        {
            _mode = mode;
        }
    }

    public async Task<IReadOnlyList<TransactionDto>> GenerateBurstAsync(string pattern, int count, CancellationToken ct = default)
    {
        var results = new List<TransactionDto>(count);
        using var scope = scopeFactory.CreateScope();
        var evaluator = scope.ServiceProvider.GetRequiredService<ITransactionEvaluationService>();

        for (int i = 0; i < count; i++)
        {
            var req = BuildScenario(pattern);
            var dto = await evaluator.EvaluateAsync(req, actor: $"simulator:{pattern}", ct);
            results.Add(dto);
        }

        return results;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Seed a small initial batch on first startup if DB is empty
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FraudShield.Api.Data.FraudDbContext>();
            if (!db.Transactions.Any())
            {
                await GenerateBurstAsync("mixed", 6, stoppingToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Initial simulator warmup skipped");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (_isRunning)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var evaluator = scope.ServiceProvider.GetRequiredService<ITransactionEvaluationService>();
                    var req = BuildScenario(_mode);
                    await evaluator.EvaluateAsync(req, actor: $"simulator:live:{_mode}", stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Live simulator tick failed");
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(2200), stoppingToken);
        }
    }

    private EvaluateTransactionRequest BuildScenario(string pattern)
    {
        string chosen = pattern;
        if (pattern == "mixed")
        {
            int roll = _rng.Next(100);
            chosen = roll switch
            {
                < 62 => "normal",
                < 76 => "card_testing",
                < 89 => "impossible_travel",
                _ => "account_takeover",
            };
        }

        var name = Names[_rng.Next(Names.Length)];
        var accountId = $"ACC-{_rng.Next(1000, 9999)}";

        return chosen switch
        {
            "card_testing" => BuildCardTesting(accountId, name),
            "impossible_travel" => BuildImpossibleTravel(accountId, name),
            "account_takeover" => BuildAccountTakeover(accountId, name),
            _ => BuildNormal(accountId, name),
        };
    }

    private EvaluateTransactionRequest BuildNormal(string accountId, string name)
    {
        var m = LegitMerchants[_rng.Next(LegitMerchants.Length)];
        return new EvaluateTransactionRequest
        {
            AccountId = accountId,
            CardholderName = name,
            MerchantName = m.Name,
            MerchantCategory = m.Category,
            CountryCode = "US",
            Currency = "USD",
            Amount = Math.Round((decimal)(12 + _rng.NextDouble() * 260), 2),
            HourOfDay = _rng.Next(8, 22),
            IsInternational = false,
            DistanceFromHomeKm = Math.Round(_rng.NextDouble() * 35, 1),
            TxVelocity1h = _rng.Next(1, 3),
            AvgAmountRatio = Math.Round(0.5 + _rng.NextDouble() * 1.4, 2),
            MerchantRiskScore = m.Risk,
            DeviceTrustScore = Math.Round(0.82 + _rng.NextDouble() * 0.17, 2),
            IsNewDevice = false,
            FailedAttempts24h = 0,
        };
    }

    private EvaluateTransactionRequest BuildCardTesting(string accountId, string name)
    {
        var m = RiskyMerchants[_rng.Next(RiskyMerchants.Length)];
        return new EvaluateTransactionRequest
        {
            AccountId = accountId,
            CardholderName = name,
            MerchantName = m.Name,
            MerchantCategory = m.Category,
            CountryCode = m.Country,
            Currency = "USD",
            Amount = Math.Round((decimal)(2.5 + _rng.NextDouble() * 45), 2),
            HourOfDay = _rng.Next(0, 5),
            IsInternational = true,
            DistanceFromHomeKm = Math.Round(800 + _rng.NextDouble() * 2800, 1),
            TxVelocity1h = _rng.Next(8, 22),
            AvgAmountRatio = Math.Round(0.3 + _rng.NextDouble() * 1.2, 2),
            MerchantRiskScore = m.Risk,
            DeviceTrustScore = Math.Round(0.12 + _rng.NextDouble() * 0.25, 2),
            IsNewDevice = true,
            FailedAttempts24h = _rng.Next(4, 11),
        };
    }

    private EvaluateTransactionRequest BuildImpossibleTravel(string accountId, string name)
    {
        var m = RiskyMerchants[_rng.Next(RiskyMerchants.Length)];
        return new EvaluateTransactionRequest
        {
            AccountId = accountId,
            CardholderName = name,
            MerchantName = m.Name,
            MerchantCategory = m.Category,
            CountryCode = m.Country,
            Currency = "USD",
            Amount = Math.Round((decimal)(680 + _rng.NextDouble() * 3200), 2),
            HourOfDay = _rng.Next(0, 23),
            IsInternational = true,
            DistanceFromHomeKm = Math.Round(4200 + _rng.NextDouble() * 7500, 1),
            TxVelocity1h = _rng.Next(3, 7),
            AvgAmountRatio = Math.Round(3.2 + _rng.NextDouble() * 4.5, 2),
            MerchantRiskScore = m.Risk,
            DeviceTrustScore = Math.Round(0.25 + _rng.NextDouble() * 0.3, 2),
            IsNewDevice = _rng.Next(0, 2) == 1,
            FailedAttempts24h = _rng.Next(1, 4),
        };
    }

    private EvaluateTransactionRequest BuildAccountTakeover(string accountId, string name)
    {
        var m = RiskyMerchants[_rng.Next(RiskyMerchants.Length)];
        return new EvaluateTransactionRequest
        {
            AccountId = accountId,
            CardholderName = name,
            MerchantName = m.Name,
            MerchantCategory = m.Category,
            CountryCode = m.Country,
            Currency = "USD",
            Amount = Math.Round((decimal)(2800 + _rng.NextDouble() * 6800), 2),
            HourOfDay = _rng.Next(1, 5),
            IsInternational = true,
            DistanceFromHomeKm = Math.Round(2200 + _rng.NextDouble() * 6000, 1),
            TxVelocity1h = _rng.Next(3, 6),
            AvgAmountRatio = Math.Round(5.5 + _rng.NextDouble() * 8.0, 2),
            MerchantRiskScore = m.Risk,
            DeviceTrustScore = Math.Round(0.08 + _rng.NextDouble() * 0.22, 2),
            IsNewDevice = true,
            FailedAttempts24h = _rng.Next(2, 7),
        };
    }
}
