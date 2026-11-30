using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Infrastructure.Data.Configurations
{
    public class DiscountConfiguration : IEntityTypeConfiguration<Discount>
    {
        public void Configure(EntityTypeBuilder<Discount> builder)
        {
            builder.HasKey(d => d.Id);

            builder.Property(d => d.Name)
                .IsRequired()
                .HasMaxLength(150);

            builder.Property(d => d.Description)
                .HasMaxLength(500);

            builder.Property(d => d.Value)
                .HasPrecision(18, 2);

            builder.Property(d => d.Type)
                .HasConversion<int>();

            builder.HasOne(d => d.Product)
                .WithMany()
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(d => d.Category)
                .WithMany()
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_Discounts_Value",
                    "([Type] = 1 AND [Value] > 0 AND [Value] <= 100) " +
                    "OR ([Type] = 2 AND [Value] > 0)");

                t.HasCheckConstraint(
                    "CK_Discounts_Target",
                    "[ProductId] IS NULL OR [CategoryId] IS NULL");

                t.HasCheckConstraint(
                    "CK_Discounts_Dates",
                    "[EndDate] > [StartDate]");
            });
        }
    }
}
