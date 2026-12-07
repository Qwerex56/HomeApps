using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class AccountLlmSettingsConfiguration : IEntityTypeConfiguration<AccountLlmSettings>
{
    public void Configure(EntityTypeBuilder<AccountLlmSettings> builder)
    {
        builder.ToTable("AccountLlmSettings");
        builder.HasKey(s => s.UserId);
        builder.Property(s => s.UserId).ValueGeneratedNever();
        builder.Property(s => s.Mode).HasConversion<string>().HasMaxLength(32);
        builder.Property(s => s.BaseUrl).HasMaxLength(500);
        builder.Property(s => s.Model).HasMaxLength(200);
        builder.Property(s => s.ApiKeyProtected).HasMaxLength(2000);
        builder.Property(s => s.TimeoutSeconds).HasDefaultValue(HouseholdLlmSettings.DefaultTimeoutSeconds);
    }
}
