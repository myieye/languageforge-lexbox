using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using UUIDNext;

namespace LcmCrdt.Project;

/// <summary>
/// Gives a project from before variants the types that <see cref="ProjectTemplate"/> gives a new one. Only without a server:
/// otherwise they come from FieldWorks, where the team may have deleted some.
/// </summary>
public static class StandardVariantTypes
{
    // Devices can sync without a server, and each may do this before it hears of the other. So all write the very same commit,
    // which counts once. Its date is before any app could delete a type, so that a deleted one stays deleted.
    // Its client is its own: sync takes a client's latest commit to mean that all its older ones are known.
    // These three are permanent.
    private static readonly HybridDateTime CommitDate = new(new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero), 0);
    private static readonly Guid ClientId = new("6f0c2b0e-6b0f-4b52-9f0a-0d1c5a3e7b94");
    private static Guid CommitId(Guid projectId) => Uuid.NewNameBased(ClientId, projectId.ToString());

    public static async Task AddIfNeverThere(LcmCrdtDbContext dbContext, DataModel dataModel, JsonSerializerOptions jsonOptions)
    {
        var project = await dbContext.ProjectData.AsNoTracking().SingleAsync();
        if (project is not { OriginDomain: null, FwProjectId: null }) return;
        // Still being created
        if (!await dbContext.Set<Commit>().AnyAsync()) return;
        var ids = CanonicalVariantTypes.All.Select(t => t.Id).ToArray();
        // A deleted type still has snapshots
        if (await dbContext.Set<ObjectSnapshot>().AnyAsync(s => ids.Contains(s.EntityId))) return;

        await ((ISyncable)dataModel).AddRangeFromSync([CreateCommit(project.Id, jsonOptions)]);
    }

    private static Commit CreateCommit(Guid projectId, JsonSerializerOptions jsonOptions)
    {
        var id = CommitId(projectId);
        // Harmony only lets a commit with a given id and date come out of JSON, as in a sync
        return JsonSerializer.SerializeToElement(new
        {
            Id = id,
            HybridDateTime = CommitDate,
            ClientId,
            ChangeEntities = CanonicalVariantTypes.All.Select((type, index) => new ChangeEntity<IChange>
            {
                Index = index,
                CommitId = id,
                EntityId = type.Id,
                Change = new CreateVariantTypeChange(type.Id, type.Name.Copy()),
                AuthoredModelVersion = LcmCrdtKernel.VariantsModelVersion
            })
        }, jsonOptions).Deserialize<Commit>(jsonOptions)!;
    }
}
