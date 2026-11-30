using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Infrastructure.Data.Configurations
{
    public class ProductReviewConfiguration
        : IEntityTypeConfiguration<ProductReview>
    {
        public void Configure(EntityTypeBuilder<ProductReview> builder)
        {
            builder.HasKey(r => r.Id);

            builder.Property(r => r.Rating)
                .IsRequired();

            builder.Property(r => r.Title)
                .HasMaxLength(150);

            builder.Property(r => r.Comment)
                .IsRequired()
                .HasMaxLength(2000);

            builder.ToTable(t =>
                t.HasCheckConstraint(
                    "CK_ProductReviews_Rating",
                    "[Rating] >= 1 AND [Rating] <= 5"));

            builder.HasOne(r => r.Product)
                .WithMany()
                .HasForeignKey(r => r.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(r => new { r.ProductId, r.UserId })
                .IsUnique();

            builder.Property(r => r.IsHidden)
                .HasDefaultValue(false);

            builder.HasIndex(r => new
            {
                r.ProductId,
                r.IsHidden,
                r.CreatedAt
            });
        }
    }
}
