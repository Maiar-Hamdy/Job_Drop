using JobDrop.Domain.Entities.Billing;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Entities.Jobs;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Infrastructure.Persistence.Configurations;

/// <summary>
/// §4.4: Add missing DB constraints (unique indexes, CHECK constraints, partial indexes).
/// </summary>
public static class ConstraintsConfiguration
{
    public static void ApplyAll(ModelBuilder builder)
    {
        // §3.1/4.4: Unique idempotency keys
        builder.Entity<global::JobDrop.Domain.Entities.Drops.Application>(b =>
        {
            b.HasIndex(a => a.IdempotencyKey)
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL")
                .HasDatabaseName("IX_Applications_IdempotencyKey_Unique");
        });

        builder.Entity<DropLedgerEntry>(b =>
        {
            b.HasIndex(e => e.IdempotencyKey)
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL")
                .HasDatabaseName("IX_DropLedgerEntries_IdempotencyKey_Unique");
        });

        // §3.2/4.4: One refund per debit
        builder.Entity<RefundLedgerEntry>(b =>
        {
            b.HasIndex(r => r.OriginalDebitId)
                .IsUnique()
                .HasDatabaseName("IX_RefundLedgerEntries_OriginalDebitId_Unique");
        });

        // §4.4: CHECK constraints for wallet balances
        builder.Entity<DropWalletBalance>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("CK_DropWalletBalance_DailyRemaining", "\"DailyRemaining\" >= 0"));
            b.ToTable(t => t.HasCheckConstraint("CK_DropWalletBalance_BonusBalance", "\"BonusBalance\" >= 0"));
            b.ToTable(t => t.HasCheckConstraint("CK_DropWalletBalance_SpecialBalance", "\"SpecialBalance\" >= 0"));
        });

        // §4.4: Daily intake cap constraint
        builder.Entity<JobDailyIntake>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("CK_JobDailyIntake_DeliveredCount", "\"DeliveredCount\" >= 0"));
        });

        // §4.4: Partial index for pending SLAs (hot path for expiration worker)
        builder.Entity<global::JobDrop.Domain.Entities.Drops.ApplicationSla>(b =>
        {
            b.HasIndex(s => s.DueAtUtc)
                .HasFilter("\"Status\" = 'Pending'")
                .HasDatabaseName("IX_ApplicationSlas_DueAtUtc_Pending");
        });
    }
}

