using Jarvis.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class AutomationConfiguration : IEntityTypeConfiguration<Automation>
{
    public void Configure(EntityTypeBuilder<Automation> builder)
    {
        builder.ToTable("Automations");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.Name).HasMaxLength(Automation.MaxNameLength);
        builder.Property(a => a.ApprovalStatus).HasConversion<string>().HasMaxLength(24);
        builder.Property(a => a.ApprovalReason).HasMaxLength(300);
        builder.Property(a => a.TriggerJson).HasColumnType("jsonb");
        builder.Property(a => a.ConditionJson).HasColumnType("jsonb");
        builder.Property(a => a.ActionsJson).HasColumnType("jsonb");
        builder.Property(a => a.LastTriggerStateJson).HasColumnType("jsonb");
        builder.Property(a => a.ConfirmedActionsHash).HasMaxLength(64);
        builder.Property(a => a.LastError).HasMaxLength(Automation.MaxErrorLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(a => a.Trigger);
        builder.Ignore(a => a.Condition);
        builder.Ignore(a => a.Actions);
        builder.HasIndex(a => a.HouseholdId);
        builder.HasIndex(a => a.AuthorUserId);
    }
}
