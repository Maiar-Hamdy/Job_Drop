using JobDrop.Domain.Entities.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobDrop.Infrastructure.Persistence.Configurations;

public class RefundLedgerEntryConfiguration : IEntityTypeConfiguration<RefundLedgerEntry>
{
    public void Configure(EntityTypeBuilder<RefundLedgerEntry> builder)
    {
        builder.ToTable("RefundLedgerEntries");
        
        builder.HasKey(x => x.Id);
        
        // BE-02: Prevent duplicate refunds - one refund per original debit
        builder.HasIndex(x => x.OriginalDebitId)
            .IsUnique()
            .HasDatabaseName("uq_refund_ledger_original_debit");
        
        builder.Property(x => x.Amount)
            .HasColumnType("numeric(18,2)");
        
        builder.Property(x => x.Reason)
            .HasMaxLength(500);
        
        builder.Property(x => x.TriggerEvent)
            .HasMaxLength(100);
    }
}
