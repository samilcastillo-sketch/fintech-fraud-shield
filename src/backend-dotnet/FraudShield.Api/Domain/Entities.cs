using System.ComponentModel.DataAnnotations;

namespace FraudShield.Api.Domain;

public class TransactionRecord
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(64)]
    public string ExternalTxId { get; set; } = string.Empty;

    [MaxLength(64)]
    public string AccountId { get; set; } = string.Empty;

    [MaxLength(120)]
    public string CardholderName { get; set; } = string.Empty;

    [MaxLength(120)]
    public string MerchantName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string MerchantCategory { get; set; } = "retail";

    [MaxLength(8)]
    public string CountryCode { get; set; } = "US";

    [MaxLength(8)]
    public string Currency { get; set; } = "USD";

    public decimal Amount { get; set; }
    public int HourOfDay { get; set; }
    public bool IsInternational { get; set; }
    public double DistanceFromHomeKm { get; set; }
    public int TxVelocity1h { get; set; }
    public double AvgAmountRatio { get; set; }
    public double MerchantRiskScore { get; set; }
    public double DeviceTrustScore { get; set; }
    public bool IsNewDevice { get; set; }
    public int FailedAttempts24h { get; set; }

    public double MlRiskScore { get; set; }
    public double RuleRiskBoost { get; set; }
    public double HybridRiskScore { get; set; }

    [MaxLength(16)]
    public string RiskLevel { get; set; } = "LOW";

    [MaxLength(16)]
    public string Decision { get; set; } = "APPROVE";

    [MaxLength(24)]
    public string ReviewStatus { get; set; } = "AUTO_RESOLVED";

    [MaxLength(64)]
    public string ModelVersion { get; set; } = "unknown";

    public bool MlFallbackUsed { get; set; }
    public double ProcessingMs { get; set; }

    public string TriggeredRulesJson { get; set; } = "[]";
    public string ExplanationsJson { get; set; } = "[]";

    [MaxLength(64)]
    public string? ReviewedBy { get; set; }

    [MaxLength(500)]
    public string? ReviewNotes { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
}

public class FraudRule
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(64)]
    public string Code { get; set; } = string.Empty;

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string Description { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;
    public double Threshold { get; set; }
    public double RiskBoost { get; set; }
    public bool ForceBlock { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AuditLogEntry
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TransactionId { get; set; }

    [MaxLength(64)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(64)]
    public string Actor { get; set; } = "system";

    [MaxLength(500)]
    public string Details { get; set; } = string.Empty;

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}
