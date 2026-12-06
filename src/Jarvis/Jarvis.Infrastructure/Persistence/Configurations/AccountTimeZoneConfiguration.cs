using Jarvis.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class AccountTimeZoneConfiguration : IEntityTypeConfiguration<AccountTimeZone>
{
    public void Configure(EntityTypeBuilder<AccountTimeZone> builder)
    {
        builder.ToTable("AccountTimeZones");
        builder.HasKey(z => z.UserId);
        builder.Property(z => z.UserId).ValueGeneratedNever();
        builder.Property(z => z.TimeZone).HasMaxLength(AccountTimeZone.MaxLength);
    }
}
