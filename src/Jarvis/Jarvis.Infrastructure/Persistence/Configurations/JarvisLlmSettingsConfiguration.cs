using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class JarvisLlmSettingsConfiguration : IEntityTypeConfiguration<JarvisLlmSettings>
{
    public void Configure(EntityTypeBuilder<JarvisLlmSettings> builder)
    {
        builder.ToTable("JarvisLlmSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.BaseUrl).HasMaxLength(500);
        builder.Property(s => s.Model).HasMaxLength(200);
        builder.Property(s => s.ApiKeyProtected).HasMaxLength(2000);
        builder.Property(s => s.AllowScopedModels).HasDefaultValue(true);
        // Defaults for the row already there; never generated, so a limit of 0 stays 0.
        builder.Property(s => s.AutomationHouseholdDailyLimit).HasDefaultValue(AutomationJarvisLimits.DefaultHouseholdDaily).ValueGeneratedNever();
        builder.Property(s => s.AutomationAccountDailyLimit).HasDefaultValue(AutomationJarvisLimits.DefaultAccountDaily).ValueGeneratedNever();
        builder.Property(s => s.AutomationTimeoutSeconds).HasDefaultValue(AutomationJarvisLimits.DefaultTimeoutSeconds).ValueGeneratedNever();
        builder.Property(s => s.DailyBudgetUsd).HasPrecision(10, 4);
        builder.Ignore(s => s.AutomationLimits);
    }
}
