using System.Runtime.ExceptionServices;
using System.Text.Json;
namespace SIL.Harmony;

internal class SyncService(JsonSerializerOptions serializerOptions)
{
    public async Task<SyncResults> SyncWithResourceUpload<TMetadata>(DataModel localModel,
        ISyncable remoteModel,
        ResourceService<TMetadata> resourceService,
        IRemoteResourceService<TMetadata> remoteResourceService,
        Guid localClientId) where TMetadata : class
    {
        await resourceService.UploadPendingResources(localClientId, remoteResourceService);
        return await localModel.SyncWith(remoteModel);
    }
    /// <summary>
    /// Syncs two ISyncables, each over the wire or in memory. Prefer the remote one to be over the wire for the best performance.
    /// </summary>
    public async Task<SyncResults> SyncWith(ISyncable localModel, ISyncable remoteModel)
    {
        if (!await localModel.ShouldSync() || !await remoteModel.ShouldSync()) return new SyncResults([], [], false);
        var localSyncState = await localModel.GetSyncState();
        var (missingFromLocal, remoteSyncState) = await remoteModel.GetChanges(localSyncState);
        //todo abort if local and remote heads are the same
        var (missingFromRemote, _) = await localModel.GetChanges(remoteSyncState);
        if (localModel is DataModel && remoteModel is DataModel)
        {
            //cloning just to simulate the objects going over the wire
            missingFromLocal = Clone(missingFromLocal);
            missingFromRemote = Clone(missingFromRemote);
        }
        var pullTask = TryAddRange(localModel, missingFromLocal);
        var pushTask = TryPush(remoteModel, missingFromRemote, remoteSyncState);
        var (pulled, pullError) = await pullTask;
        var (pushed, pushError) = await pushTask;
        ThrowIfAnyErrors([pullError, pushError]);
        return new SyncResults(pulled, pushed, true);
    }
    public async Task SyncMany(ISyncable localModel, ISyncable[] remotes)
    {
        var localSyncState = await localModel.GetSyncState();
        var remoteSyncStates = new SyncState[remotes.Length];
        List<Exception?> errors = [];
        for (var i = 0; i < remotes.Length; i++)
        {
            var remote = remotes[i];
            var (missingFromLocal, remoteSyncState) = await remote.GetChanges(localSyncState);
            if (localModel is DataModel && remote is DataModel)
            {
                //cloning just to simulate the objects going over the wire
                missingFromLocal = Clone(missingFromLocal);
            }
            remoteSyncStates[i] = remoteSyncState;
            errors.Add((await TryAddRange(localModel, missingFromLocal)).Error);
        }
        // Now the localModel has the changes it could apply from all remotes, so all remotes will get the changes from the localModel as well as all other remotes
        for (var i = 0; i < remotes.Length; i++)
        {
            var remote = remotes[i];
            var remoteSyncState = remoteSyncStates[i];
            var (missingFromRemote, _) = await localModel.GetChanges(remoteSyncState);
            if (localModel is DataModel && remote is DataModel)
            {
                //cloning just to simulate the objects going over the wire
                missingFromRemote = Clone(missingFromRemote);
            }
            errors.Add((await TryPush(remote, missingFromRemote, remoteSyncState)).Error);
        }
        ThrowIfAnyErrors(errors);
    }

    /// <summary>
    /// A big push that fails may be too much for the connection, so it is sent again in parts. When those fail too:
    /// commits before the remote's head only repair a gap. If they are refused, the others are sent without them so that
    /// edits still arrive, as they did before gaps were repaired. The error is still the result: the remote lacks commits
    /// until a later sync repairs the gap.
    /// </summary>
    private static async Task<(Commit[] Added, Exception? Error)> TryPush(ISyncable remote, Commit[] commits, SyncState remoteState)
    {
        var push = await TryAddRange(remote, commits);
        if (push.Error is null) return push;
        List<Commit> addedInParts = [];
        Commit[][] parts = [.. InParts(commits)];
        //a single part is what just failed
        if (parts.Length > 1)
        {
            var sent = 0;
            foreach (var part in parts)
            {
                var (addedPart, partError) = await TryAddRange(remote, part);
                if (partError is not null) break;
                addedInParts.AddRange(addedPart);
                sent++;
            }
            if (sent == parts.Length) return ([.. addedInParts], null);
            commits = [.. parts.Skip(sent).SelectMany(part => part)];
        }
        //a clock that was set back repeats the head's time, so an edit can be in the head's millisecond, but so can a refused repair
        var newCommits = await TryPushNewer((time, head) => time >= head) ?? await TryPushNewer((time, head) => time > head);
        return ([.. addedInParts, .. newCommits ?? []], push.Error);

        async Task<Commit[]?> TryPushNewer(Func<long, long, bool> isNewer)
        {
            Commit[] newer = [.. commits.Where(c => remoteState.GetClientState(c.ClientId) is not { } state
                                                    || isNewer(c.DateTime.ToUnixTimeMilliseconds(), state.MaxTimestamp))];
            //the same commits would fail again
            if (newer.Length == commits.Length) return null;
            commits = newer;
            var (added, error) = await TryAddRange(remote, newer);
            return error is null ? added : null;
        }
    }

    /// <summary>How many changes make a part full. A commit is never split.</summary>
    internal const int PushPartChanges = 2000;

    /// <summary>Oldest first, so that no edit arrives before what it edits.</summary>
    private static IEnumerable<Commit[]> InParts(Commit[] commits)
    {
        List<Commit> part = [];
        var changes = 0;
        foreach (var commit in commits.DefaultOrder())
        {
            part.Add(commit);
            changes += commit.ChangeEntities.Count;
            if (changes < PushPartChanges) continue;
            yield return [.. part];
            part.Clear();
            changes = 0;
        }
        if (part.Count > 0) yield return [.. part];
    }

    //don't fail fast: if neither direction lands, the next sync sends the same commits and fails the same way
    private static async Task<(Commit[] Added, Exception? Error)> TryAddRange(ISyncable model, Commit[] commits)
    {
        if (commits.Length == 0) return ([], null);
        try
        {
            return (await model.AddRangeFromSync(commits), null);
        }
        catch (Exception e)
        {
            return ([], e);
        }
    }

    internal static void ThrowIfAnyErrors(IEnumerable<Exception?> errors)
    {
        Exception[] thrown = [.. errors.OfType<Exception>()];
        if (thrown.Length == 1) ExceptionDispatchInfo.Throw(thrown[0]);
        if (thrown.Length > 1) throw new AggregateException(thrown);
    }
    private T Clone<T>(T source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var json = JsonSerializer.Serialize(source, serializerOptions);
        var clone = JsonSerializer.Deserialize<T>(json, serializerOptions);
        return clone ?? throw new NullReferenceException("unable to clone object type " + typeof(T));
    }
}

