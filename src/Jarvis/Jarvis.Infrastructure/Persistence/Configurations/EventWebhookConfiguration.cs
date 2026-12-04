using System.Text.Json;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class EventWebhookConfiguration : IEntityTypeConfiguration<EventWebhook>
{
    public void Configure(EntityTypeBuilder<EventWebhook> builder)
    {
        builder.ToTable("EventWebhooks");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.ClientId).HasMaxLength(EventWebhook.MaxClientIdLength);
        builder.Property(w => w.Url).HasMaxLength(EventWebhook.MaxUrlLength);
        builder.Property(w => w.SecretHash).HasMaxLength(128);
        builder.Property(w => w.EncryptedSecret).HasMaxLength(512);
        builder.Property(w => w.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(w => w.LastError).HasMaxLength(EventWebhook.MaxErrorLength);
        builder.Property(w => w.EventTypes)
            .HasConversion(
                types => JsonSerializer.Serialize(types, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<string[]>(json, JsonSerializerOptions.Default)!,
                new ValueComparer<string[]>(
                    (a, b) => a!.SequenceEqual(b!),
                    types => types.Aggregate(0, (hash, type) => HashCode.Combine(hash, type)),
                    types => types.ToArray()))
            .HasColumnType("jsonb");
        builder.HasIndex(w => new { w.UserId, w.SessionId });
        builder.HasIndex(w => w.HouseholdId);
    }
}
