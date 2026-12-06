using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Infrastructure.Data.Configurations
{
    public class OrderConfiguration : IEntityTypeConfiguration<Order>
    {
        public void Configure(EntityTypeBuilder<Order> builder)
        {
            builder.HasKey(o => o.Id);

            builder.Property(o => o.Subtotal)
                .HasPrecision(18, 2);

            builder.Property(o => o.ShippingCost)
                .HasPrecision(18, 2);

            builder.Property(o => o.TaxAmount)
                .HasPrecision(18, 2);

            builder.Property(o => o.TotalAmount)
                .HasPrecision(18, 2);

            builder.Property(o => o.RecipientName)
                .IsRequired()
                .HasMaxLength(150);

            builder.Property(o => o.PhoneNumber)
                .IsRequired()
                .HasMaxLength(30);

            builder.Property(o => o.AddressLine)
                .IsRequired()
                .HasMaxLength(300);

            builder.Property(o => o.City)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(o => o.PostalCode)
                .IsRequired()
                .HasMaxLength(20);

            builder.Property(o => o.Country)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(o => o.Status)
                .HasConversion<int>();

            builder.Property(o => o.PaymentStatus)
                .HasConversion<int>();

            builder.Property(o => o.PaymentMethod)
                .HasConversion<int>();

            builder.Property(o => o.DiscountAmount)
                .HasPrecision(18, 2);

            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(o => o.CreatedAt);

            builder.HasIndex(o => new { o.UserId, o.CreatedAt });
            builder.HasIndex(o => new { o.UserId, o.CheckoutKey })
                .IsUnique()
                .HasFilter("[CheckoutKey] IS NOT NULL");

            builder.Property(o => o.CheckoutRequestFingerprint).HasColumnType("char(64)");

            builder.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Orders_CheckoutIdentity",
                    "([CheckoutKey] IS NULL AND [CheckoutRequestFingerprint] IS NULL) OR " +
                    "([CheckoutKey] IS NOT NULL AND [CheckoutRequestFingerprint] IS NOT NULL " +
                    "AND [CheckoutKey] <> '00000000-0000-0000-0000-000000000000')");

                t.HasCheckConstraint(
                    "CK_Orders_Subtotal",
                    "[Subtotal] >= 0");

                t.HasCheckConstraint(
                    "CK_Orders_ShippingCost",
                    "[ShippingCost] >= 0");

                t.HasCheckConstraint(
                    "CK_Orders_TaxAmount",
                    "[TaxAmount] >= 0");

                t.HasCheckConstraint(
                    "CK_Orders_TotalAmount",
                    "[TotalAmount] >= 0");

                t.HasCheckConstraint(
                    "CK_Orders_DiscountAmount",
                    "[DiscountAmount] >= 0 AND " +
                    "[DiscountAmount] <= [Subtotal]");
            });
        }
    }
}
