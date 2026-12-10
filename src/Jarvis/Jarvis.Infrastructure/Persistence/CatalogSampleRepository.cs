using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class CatalogSampleRepository(JarvisDbContext db) : ICatalogSampleRepository
{
    public async Task<IReadOnlyList<CatalogSample>> ListAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken) =>
        await db.CatalogSamples.AsNoTracking().Where(s => s.Scope == scope && s.HouseholdId == ownerId).ToListAsync(cancellationToken);

    public Task<CatalogSample?> FindAsync(EventScope scope, Guid ownerId, string toolName, CancellationToken cancellationToken) =>
        db.CatalogSamples.FirstOrDefaultAsync(s => s.Scope == scope && s.HouseholdId == ownerId && s.ToolName == toolName, cancellationToken);

    public Task UpsertAsync(CatalogSample sample, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "CatalogSamples" ("Id", "Scope", "HouseholdId", "ToolName", "SourceVersion", "OutputSchemaJson", "SampledAt")
            VALUES ({sample.Id}, {sample.Scope.ToString()}, {sample.HouseholdId}, {sample.ToolName}, {sample.SourceVersion}, {sample.OutputSchemaJson}::jsonb, {sample.SampledAt.ToUniversalTime()})
            ON CONFLICT ("Scope", "HouseholdId", "ToolName") DO UPDATE
            SET "SourceVersion" = EXCLUDED."SourceVersion", "OutputSchemaJson" = EXCLUDED."OutputSchemaJson", "SampledAt" = EXCLUDED."SampledAt"
            """,
            cancellationToken);

    public Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.CatalogSamples.Where(s => s.Scope == EventScope.Account && s.HouseholdId == userId).ExecuteDeleteAsync(cancellationToken);
}
