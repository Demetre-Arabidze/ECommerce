using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Infrastructure.Data.Configurations
{
    public class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
    {
        public void Configure(EntityTypeBuilder<OrderItem> builder)
        {
            builder.HasKey(oi => oi.Id);

            builder.Property(oi => oi.ProductName)
                .IsRequired()
                .HasMaxLength(150);

            builder.Property(oi => oi.UnitPrice)
                .HasPrecision(18, 2);

            builder.Property(oi => oi.TotalPrice)
                .HasPrecision(18, 2);

            builder.Property(oi => oi.DiscountAmount)
                .HasPrecision(18, 2);

            builder.Property(oi => oi.DiscountName)
                .HasMaxLength(150);

            builder.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_OrderItems_Quantity",
                    "[Quantity] > 0");

                t.HasCheckConstraint(
                    "CK_OrderItems_UnitPrice",
                    "[UnitPrice] >= 0");

                t.HasCheckConstraint(
                    "CK_OrderItems_TotalPrice",
                    "[TotalPrice] = [UnitPrice] * [Quantity]");

                t.HasCheckConstraint(
                    "CK_OrderItems_DiscountAmount",
                    "[DiscountAmount] >= 0 AND " +
                    "[DiscountAmount] <= [TotalPrice]");
            });

            builder.HasOne(oi => oi.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(oi => oi.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(oi => oi.Product)
                .WithMany()
                .HasForeignKey(oi => oi.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
