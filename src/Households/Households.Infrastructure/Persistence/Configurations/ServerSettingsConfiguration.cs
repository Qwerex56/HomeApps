using Households.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Households.Infrastructure.Persistence.Configurations;

internal sealed class ServerSettingsConfiguration : IEntityTypeConfiguration<HouseholdsServerSettings>
{
    public void Configure(EntityTypeBuilder<HouseholdsServerSettings> builder)
    {
        builder.ToTable("ServerSettings");
        builder.HasKey(s => s.Key);
        builder.Property(s => s.Key).HasMaxLength(HouseholdsServerSettings.MaxKeyLength);
    }
}
