using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class HouseholdLlmSettingsConfiguration : IEntityTypeConfiguration<HouseholdLlmSettings>
{
    public void Configure(EntityTypeBuilder<HouseholdLlmSettings> builder)
    {
        builder.ToTable("HouseholdLlmSettings");
        builder.HasKey(s => s.HouseholdId);
        builder.Property(s => s.HouseholdId).ValueGeneratedNever();
        builder.Property(s => s.Mode).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.OnlyHouseholdOrServer).HasDefaultValue(false);
        builder.Property(s => s.BaseUrl).HasMaxLength(500);
        builder.Property(s => s.Model).HasMaxLength(200);
        builder.Property(s => s.ApiKeyProtected).HasMaxLength(2000);
        builder.Property(s => s.TimeoutSeconds).HasDefaultValue(HouseholdLlmSettings.DefaultTimeoutSeconds);
        builder.Property(s => s.ConsentStatus).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(s => s.DesktopUserId).HasFilter("\"DesktopUserId\" IS NOT NULL");
    }
}
