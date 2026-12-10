using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FraudShield.Api.Contracts;

public sealed record EvaluateTransactionRequest
{
    [Required, MaxLength(64)]
    public string AccountId { get; init; } = "ACC-1042";

    [Required, MaxLength(120)]
    public string CardholderName { get; init; } = "Carlos Mendez";

    [Required, MaxLength(120)]
    public string MerchantName { get; init; } = "Global Tech Store";

    [MaxLength(64)]
    public string MerchantCategory { get; init; } = "electronics";

    [MaxLength(8)]
    public string CountryCode { get; init; } = "US";

    [MaxLength(8)]
    public string Currency { get; init; } = "USD";

    [Range(0.01, 1_000_000)]
    public decimal Amount { get; init; }

    [Range(0, 23)]
    public int? HourOfDay { get; init; }

    public bool IsInternational { get; init; }

    [Range(0, 25000)]
    public double DistanceFromHomeKm { get; init; }

    [Range(0, 500)]
    public int TxVelocity1h { get; init; } = 1;

    [Range(0.01, 500)]
    public double AvgAmountRatio { get; init; } = 1.0;

    [Range(0.0, 1.0)]
    public double MerchantRiskScore { get; init; } = 0.15;

    [Range(0.0, 1.0)]
    public double DeviceTrustScore { get; init; } = 0.90;

    public bool IsNewDevice { get; init; }

    [Range(0, 100)]
    public int FailedAttempts24h { get; init; }
}

public sealed record RiskFactorDto(
    string Feature,
    string Label,
    double Impact,
    string Value
);

public sealed record TransactionDto(
    Guid Id,
    string ExternalTxId,
    string AccountId,
    string CardholderName,
    string MerchantName,
    string MerchantCategory,
    string CountryCode,
    string Currency,
    decimal Amount,
    int HourOfDay,
    bool IsInternational,
    double DistanceFromHomeKm,
    int TxVelocity1h,
    double AvgAmountRatio,
    double MerchantRiskScore,
    double DeviceTrustScore,
    bool IsNewDevice,
    int FailedAttempts24h,
    double MlRiskScore,
    double RuleRiskBoost,
    double HybridRiskScore,
    string RiskLevel,
    string Decision,
    string ReviewStatus,
    string ModelVersion,
    bool MlFallbackUsed,
    double ProcessingMs,
    IReadOnlyList<string> TriggeredRules,
    IReadOnlyList<RiskFactorDto> Explanations,
    string? ReviewedBy,
    string? ReviewNotes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt
);

public sealed record AnalystReviewRequest
{
    [Required]
    [RegularExpression("^(APPROVE|BLOCK)$", ErrorMessage = "Decision must be APPROVE or BLOCK.")]
    public string Decision { get; init; } = "APPROVE";

    [MaxLength(500)]
    public string? Notes { get; init; }
}

public sealed record RuleUpdateRequest
{
    public bool IsEnabled { get; init; }
    public double Threshold { get; init; }

    [Range(0.0, 1.0)]
    public double RiskBoost { get; init; }

    public bool ForceBlock { get; init; }
}

public sealed record DashboardMetricsDto(
    int TotalTransactions,
    int ApprovedCount,
    int ReviewPendingCount,
    int BlockedCount,
    decimal TotalVolumeUsd,
    decimal BlockedVolumeUsd,
    double FraudRatePercent,
    double AverageProcessingMs,
    int FallbackCount,
    IDictionary<string, int> RiskDistribution
);

public sealed record SimulatorBurstRequest
{
    [RegularExpression("^(mixed|normal|card_testing|impossible_travel|account_takeover)$")]
    public string Pattern { get; init; } = "mixed";

    [Range(1, 25)]
    public int Count { get; init; } = 6;
}

public sealed record LoginRequest(string Username, string Password);

public sealed record LoginResponse(
    string Token,
    string Username,
    string Role,
    DateTimeOffset ExpiresAt
);

// Python ML service contracts
public sealed record MlPredictRequest(
    [property: JsonPropertyName("transaction_id")] string TransactionId,
    [property: JsonPropertyName("amount")] double Amount,
    [property: JsonPropertyName("hour_of_day")] int HourOfDay,
    [property: JsonPropertyName("is_international")] bool IsInternational,
    [property: JsonPropertyName("distance_from_home_km")] double DistanceFromHomeKm,
    [property: JsonPropertyName("tx_velocity_1h")] int TxVelocity1h,
    [property: JsonPropertyName("avg_amount_ratio")] double AvgAmountRatio,
    [property: JsonPropertyName("merchant_risk_score")] double MerchantRiskScore,
    [property: JsonPropertyName("device_trust_score")] double DeviceTrustScore,
    [property: JsonPropertyName("is_new_device")] bool IsNewDevice,
    [property: JsonPropertyName("failed_attempts_24h")] int FailedAttempts24h
);

public sealed record MlRiskFactor(
    [property: JsonPropertyName("feature")] string Feature,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("impact")] double Impact,
    [property: JsonPropertyName("value")] string Value
);

public sealed record MlPredictResponse(
    [property: JsonPropertyName("transaction_id")] string TransactionId,
    [property: JsonPropertyName("risk_score")] double RiskScore,
    [property: JsonPropertyName("risk_level")] string RiskLevel,
    [property: JsonPropertyName("decision")] string Decision,
    [property: JsonPropertyName("model_version")] string ModelVersion,
    [property: JsonPropertyName("inference_ms")] double InferenceMs,
    [property: JsonPropertyName("explanations")] List<MlRiskFactor> Explanations
);

public sealed record MlHealthResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("model_loaded")] bool ModelLoaded,
    [property: JsonPropertyName("model_version")] string ModelVersion,
    [property: JsonPropertyName("trained_at")] string TrainedAt,
    [property: JsonPropertyName("metrics")] Dictionary<string, double> Metrics
);
