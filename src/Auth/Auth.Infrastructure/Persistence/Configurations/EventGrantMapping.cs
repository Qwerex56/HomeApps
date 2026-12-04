using System.Text.Json;
using Auth.Domain.ConnectedApps;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Auth.Infrastructure.Persistence.Configurations;

/// <summary>The event scope columns an authorization code and a session share (household-events D7).</summary>
internal static class EventGrantMapping
{
    public static void MapEventGrant<T>(this EntityTypeBuilder<T> builder)
        where T : class
    {
        builder.Property<bool>("EventsRead");
        builder.Property<bool>("EventsWebhook");
        builder.Property<bool>("EventsLocation");
        builder.Property<bool>("EventsAccount");
        builder.Property<Guid[]>("EventsHouseholdIds")
            .HasConversion(
                ids => JsonSerializer.Serialize(ids, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<Guid[]>(json, JsonSerializerOptions.Default)!,
                new ValueComparer<Guid[]>(
                    (a, b) => a!.SequenceEqual(b!),
                    ids => ids.Aggregate(0, (hash, id) => HashCode.Combine(hash, id)),
                    ids => ids.ToArray()))
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb");
        builder.Property<string?>("EventsWebhookHost").HasMaxLength(EventGrant.WebhookHostMaxLength);
        builder.Ignore("Events");
    }
}
