using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class BusEventConfiguration : IEntityTypeConfiguration<BusEvent>
{
    public void Configure(EntityTypeBuilder<BusEvent> builder)
    {
        builder.ToTable("BusEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Visibility).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Source).HasMaxLength(BusEvent.MaxSourceLength);
        builder.Property(e => e.Type).HasMaxLength(BusEvent.MaxTypeLength);
        builder.Property(e => e.Summary).HasMaxLength(BusEvent.MaxSummaryLength);
        builder.Property(e => e.DataJson).HasColumnType("jsonb");
        builder.HasIndex(e => new { e.HouseholdId, e.Id });
        builder.HasIndex(e => new { e.UserId, e.Id });
        builder.HasIndex(e => e.ExpiresAt);

        // Events without a message id (NULL) are distinct to Postgres.
        builder.HasIndex(e => new { e.SourceMessageId, e.Source }).IsUnique();
    }
}
