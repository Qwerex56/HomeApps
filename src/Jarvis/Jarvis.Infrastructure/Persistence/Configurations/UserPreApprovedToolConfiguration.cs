using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class UserPreApprovedToolConfiguration : IEntityTypeConfiguration<UserPreApprovedTool>
{
    public void Configure(EntityTypeBuilder<UserPreApprovedTool> builder)
    {
        builder.ToTable("UserPreApprovedTools");
        builder.HasKey(x => new { x.UserId, x.ToolName });
        builder.Property(x => x.ToolName).HasMaxLength(128).IsRequired();
    }
}
