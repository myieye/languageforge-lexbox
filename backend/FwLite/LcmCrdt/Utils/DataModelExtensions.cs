using SIL.Harmony;

namespace LcmCrdt.Utils;

public static class DataModelExtensions
{
    /// <summary>Null when it wasn't there: an edit can be older than the create, or here before it, see MissingEntityHandling in <see cref="LcmCrdtKernel"/></summary>
    public static async Task<object?> FindAtCommit(this DataModel dataModel, Guid commitId, Guid entityId)
    {
        await using var model = await dataModel.OpenAtCommit(commitId);
        return (await model.GetSnapshot(entityId))?.Entity.DbObject;
    }
}
