using FraudShield.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Data;

public class FraudDbContext(DbContextOptions<FraudDbContext> options) : DbContext(options)
{
    public DbSet<TransactionRecord> Transactions => Set<TransactionRecord>();
    public DbSet<FraudRule> FraudRules => Set<FraudRule>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TransactionRecord>(entity =>
        {
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.RiskLevel);
            entity.HasIndex(x => x.Decision);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<FraudRule>(entity =>
        {
            entity.HasIndex(x => x.Code).IsUnique();
        });
    }

    public static async Task SeedAsync(FraudDbContext db)
    {
        if (!await db.FraudRules.AnyAsync())
        {
            db.FraudRules.AddRange(
                new FraudRule
                {
                    Code = "HIGH_AMOUNT",
                    Name = "High Value Transfer",
                    Description = "Flags transactions exceeding the configured USD threshold.",
                    IsEnabled = true,
                    Threshold = 5000,
                    RiskBoost = 0.22,
                    ForceBlock = false,
                },
                new FraudRule
                {
                    Code = "VELOCITY_SPIKE",
                    Name = "Card Testing / Velocity Spike",
                    Description = "Triggers when 1-hour transaction velocity exceeds threshold.",
                    IsEnabled = true,
                    Threshold = 6,
                    RiskBoost = 0.28,
                    ForceBlock = false,
                },
                new FraudRule
                {
                    Code = "IMPOSSIBLE_TRAVEL",
                    Name = "Impossible Geo Distance",
                    Description = "Flags international transactions far from cardholder baseline location.",
                    IsEnabled = true,
                    Threshold = 3000,
                    RiskBoost = 0.25,
                    ForceBlock = false,
                },
                new FraudRule
                {
                    Code = "FAILED_ATTEMPTS_LOCK",
                    Name = "Brute-Force / Failed Attempts",
                    Description = "Blocks or escalates after excessive failed attempts in 24h.",
                    IsEnabled = true,
                    Threshold = 5,
                    RiskBoost = 0.30,
                    ForceBlock = true,
                },
                new FraudRule
                {
                    Code = "HIGH_RISK_MERCHANT",
                    Name = "High-Risk Merchant Category",
                    Description = "Adds risk weight when merchant risk index exceeds threshold.",
                    IsEnabled = true,
                    Threshold = 0.75,
                    RiskBoost = 0.18,
                    ForceBlock = false,
                }
            );
            await db.SaveChangesAsync();
        }
    }
}
