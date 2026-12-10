using Jarvis.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class JarvisAutomationUsageConfiguration : IEntityTypeConfiguration<JarvisAutomationUsage>
{
    public void Configure(EntityTypeBuilder<JarvisAutomationUsage> builder)
    {
        builder.ToTable("JarvisAutomationUsages");
        builder.HasKey(u => new { u.Scope, u.ScopeId, u.DateUtc });
        builder.Property(u => u.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(u => u.EstimatedCostUsd).HasPrecision(10, 4);
    }
}
