using Jarvis.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class AutomationRunConfiguration : IEntityTypeConfiguration<AutomationRun>
{
    public void Configure(EntityTypeBuilder<AutomationRun> builder)
    {
        builder.ToTable("AutomationRuns");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(r => r.Summary).HasMaxLength(Automation.MaxErrorLength);
        builder.Property(r => r.Error).HasMaxLength(Automation.MaxErrorLength);
        builder.Property(r => r.StepsJson).HasColumnType("jsonb");
        builder.Property(r => r.OutputsJson).HasColumnType("jsonb");
        builder.Property(r => r.TriggeredVia).HasMaxLength(16);
        builder.HasOne<AutomationRun>().WithMany().HasForeignKey(r => r.ParentRunId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(r => r.ParentRunId).HasFilter("\"ParentRunId\" IS NOT NULL");
        builder.HasOne<Automation>().WithMany().HasForeignKey(r => r.AutomationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.AutomationId, r.TriggerEventId }).IsUnique();
        builder.HasIndex(r => r.StartedAt);
        builder.HasIndex(r => new { r.AutomationId, r.StartedAt });
    }
}
