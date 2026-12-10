using Jarvis.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jarvis.Infrastructure.Persistence.Configurations;

internal sealed class CatalogSampleConfiguration : IEntityTypeConfiguration<CatalogSample>
{
    public void Configure(EntityTypeBuilder<CatalogSample> builder)
    {
        builder.ToTable("CatalogSamples");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.ToolName).HasMaxLength(CatalogSample.MaxToolLength);
        builder.Property(s => s.SourceVersion).HasMaxLength(CatalogSample.MaxVersionLength);
        builder.Property(s => s.OutputSchemaJson).HasColumnType("jsonb");
        builder.HasIndex(s => new { s.Scope, s.HouseholdId, s.ToolName }).IsUnique();
    }
}
