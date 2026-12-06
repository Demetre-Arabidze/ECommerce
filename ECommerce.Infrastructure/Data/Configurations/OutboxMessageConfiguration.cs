using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Infrastructure.Data.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.DeduplicationKeyHash).HasColumnType("binary(32)");
        builder.Property(message => message.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(message => message.AvailableAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(message => message.LastFailure).HasMaxLength(32).IsUnicode(false);

        builder.HasIndex(message => message.DeduplicationKeyHash).IsUnique();
        builder.HasIndex(message => new { message.AvailableAtUtc, message.Id })
            .HasFilter("[AvailableAtUtc] IS NOT NULL");
    }
}
