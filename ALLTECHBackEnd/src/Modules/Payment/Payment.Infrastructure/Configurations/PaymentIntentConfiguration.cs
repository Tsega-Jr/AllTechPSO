using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AllTech.Payments.Infrastructure.Models.Transactions;

namespace AllTech.Payments.Infrastructure.Configurations;

public class PaymentIntentConfiguration : IEntityTypeConfiguration<PaymentIntent>
{
    public void Configure(EntityTypeBuilder<PaymentIntent> builder)
    {
        builder.ToTable("PaymentIntentsV13");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrderReference)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.Currency)
            .IsRequired()
            .HasMaxLength(3);

        builder.Property(x => x.Amount)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.AmountCaptured)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m);

        builder.Property(x => x.AmountRefunded)
            .HasPrecision(18, 4)
            .HasDefaultValue(0m);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.PaymentMethod)
            .HasMaxLength(64);

        builder.Property(x => x.ProviderCode)
            .HasMaxLength(64);

        builder.Property(x => x.ClientSecret)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.CustomerId)
            .HasMaxLength(128);

        builder.Property(x => x.Description)
            .HasMaxLength(512);

        builder.Property(x => x.ReturnUrl)
            .HasMaxLength(1024);

        builder.Property(x => x.CancelUrl)
            .HasMaxLength(1024);

        // Concurrency token for optimistic locking
        builder.Property(x => x.Version)
            .IsConcurrencyToken();

        builder.HasIndex(x => x.MerchantId);
        builder.HasIndex(x => new { x.MerchantId, x.OrderReference });
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.ClientSecret).IsUnique();

        builder.HasMany(x => x.Transactions)
            .WithOne(t => t.PaymentIntent)
            .HasForeignKey(t => t.PaymentIntentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
