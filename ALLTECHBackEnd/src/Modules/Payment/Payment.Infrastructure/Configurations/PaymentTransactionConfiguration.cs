using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AllTech.Payments.Infrastructure.Models.Transactions;

namespace AllTech.Payments.Infrastructure.Configurations;

public class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.TransactionReference)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.ProviderReference)
            .HasMaxLength(128);

        builder.Property(x => x.Type)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Amount)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.FeeAmount)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m);

        builder.Property(x => x.Currency)
            .IsRequired()
            .HasMaxLength(3);

        builder.Property(x => x.ErrorCode)
            .HasMaxLength(64);

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(512);

        builder.HasIndex(x => x.TransactionReference).IsUnique();
        builder.HasIndex(x => x.ProviderReference);
        builder.HasIndex(x => x.PaymentIntentId);
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.Status);
    }
}
