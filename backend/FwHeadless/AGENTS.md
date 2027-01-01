# FwHeadless

Headless service for FieldWorks data processing. Handles Mercurial sync, FwData conversion, and SendReceive operations.

## ⚠️ CRITICAL: Data Loss Risk

**FwHeadless is where user data can be permanently lost.** This service:
- Syncs between FieldWorks (FwData) and LexBox (CRDT)
- Performs Mercurial Send/Receive operations
- Converts between data formats

**A bug here can:**
- Overwrite user edits from FieldWorks desktop
- Corrupt the Mercurial repository
- Lose data during format conversion
- Create divergent data that can't be reconciled

## 🔒 Debugging real projects: privacy and cluster access

Investigating a sync problem often means looking at a real user's project. That data is private: NEVER put project codes, project/language names, user names, or stats that identify a specific project into GitHub issues/PRs/comments or anywhere else online — describe the case generically and hand identifying details to the user privately. And NEVER access a k8s cluster without explicit permission (one local-dev exception). Full rules in the root `AGENTS.md` (🔒 Privacy and Production Access).

---

## Quick Start

```bash
# Run locally
dotnet run --project FwHeadless.csproj

# Run tests
dotnet test ../FwLite/FwLiteProjectSync.Tests
```

## Architecture

```mermaid
flowchart TD
    subgraph LEXBOX[LexBox Server]
        HARMONY[Harmony/CRDT sync]
    end
    
    subgraph HEADLESS[FwHeadless]
        CRDT[CrdtSync Service]
        SR[SendReceive Service]
        FWBRIDGE[FwData Bridge<br/>via FwLite]
    end
    
    subgraph HG[Mercurial Repository - hgweb]
        FWDATA[FwData XML]
    end
    
    subgraph FW[FieldWorks Desktop]
        CLASSIC[Classic Send/Receive]
    end
    
    LEXBOX <--> HEADLESS
    HEADLESS <--> HG
    HG <--> FW
    
    style HEADLESS fill:#ff9,stroke:#333
```

## Project Structure

| Directory | Risk Level | Purpose |
|-----------|------------|---------|
| `Services/` | 🔴 Critical | Core sync and processing services |
| `Mercurial/` | 🔴 Critical | Mercurial repository operations |
| `MercurialExtensions/` | 🟡 Medium | Custom hg extensions |
| `Controllers/` | 🟢 Low | API endpoints |
| `Routes/` | 🟢 Low | Route handlers |
| `Media/` | 🟡 Medium | Media file handling |

---

## 🔴 CRITICAL: The Sync Flow

### Full Sync Cycle

```mermaid
flowchart TD
    A["1. User clicks Sync (FW Lite dialog<br/>or LexBox project page)"] --> B["2. POST /api/merge/execute queues a job;<br/>SyncHostedService drains the queue,<br/>one project at a time server-wide"]
    B --> C[3. Load FwData project<br/>FwDataFactory]
    C --> D[4. Sync FwData ↔ fork of the CRDT<br/>CrdtFwdataProjectSyncService]
    D --> E[5. Send/Receive, then sync the fork → LexBox server → CRDT<br/>CrdtSyncService]
    E --> G[6. FieldWorks user gets changes on next S/R]
    
    style D fill:#f99,stroke:#333
    style E fill:#f99,stroke:#333
```

**Critical steps highlighted** - Steps 4 and 5 are where data loss can occur.

**User docs promise:** the merge runs only when someone presses Sync (no schedule), one project at a time, and a project's first sync can take minutes. Change that? Update `docs/site/fw-lite/how-sync-works.mdx`, `docs/site/src/components/SyncExplainer/syncScenarios.ts`, `docs/site/lexbox/fw-lite.md` and `docs/site/technical/sync/fwheadless-merge.md` in the same PR.

Job outcomes are `SyncJobResult.Status` (`LexCore/Sync/SyncJobResult.cs`); the `SyncJob*`/`TimedOut*` ones are polling outcomes, and results stay cached 30 s. A Chorus rollback blocks the project (HTTP 423 at the trigger, re-checked in the worker); unblock with `POST /api/fw-lite/sync/unblock?projectId=...` (no UI; admins only). 🚨 A merge writes to a fork of `crdt.sqlite` in `pending_merge/`, never to `crdt.sqlite` itself, and stays there until its Send/Receive succeeded **and** it is in `crdt.sqlite`, normally by way of Lexbox (if that fails, straight from the fork, and `HarmonySyncScheduler` uploads it); the next sync finishes it (`SyncWorker.MergeInFork` and `PublishAndFinish`, `PendingMergeService`). The order is what keeps edits safe: record the merge before saving FwData, take its snapshot before the fork syncs with Lexbox, publish only what was sent, and replace the project's snapshot last. Never commit anything but the merge with its id: the id in hg is the only proof that FieldWorks has it. Never replace the snapshot or run a Send/Receive without looking for a pending merge first, and never upload a fork any other way: all forks share one Harmony client id. Whether to Send/Receive depends on whether the fwdata file was written, never on `FwdataChanges`, which is only for reports. An FwHeadless from before pending merges ignores them and brings the overwrites back, so check for `pending_merge/state.json` in the project folders before rolling back, and sync those projects again while the new version still runs. After the next deploy, `SyncWorker.SetupFwData` moves a merge that is out of date by then to `pending_merge_outdated_*`, after a Send/Receive for what of it was never committed: nothing but `Finish` may replace the project's snapshot while a merge is pending, and that is how it can tell. If you add another way to write the snapshot, end the pending merge there. Whoever deletes `crdt.sqlite` by hand has to delete `pending_merge/` too. `Testing/FwHeadless/Services/InterruptedSyncTests.cs` fails or kills a sync at every step; extend it when you add a step (`MergeInForkTests.cs` has what others may see of a merge). `RandomMergeRecoveryTests` in the sync simulator does the same to random merges and edits. What FieldWorks lacks (the sync status) counts from `{project}_sent_to_fieldworks.json`, not from our CRDT copy, which is ahead of FieldWorks between merges (`SentToFieldWorks`); a merge's own one waits in `pending_merge/` with its snapshot, and both replace the project's together. The snapshot is `{project}_snapshot.json`; why it's written after the post-merge Send/Receive and from the Harmony API is in `SyncWorker.ExecuteSync` (`Services/SyncHostedService.cs`).

### Key Services

| Service | Purpose | Danger Level |
|---------|---------|--------------|
| `CrdtSyncService` | Syncs Harmony CRDT with LexBox server | 🔴 High |
| `SendReceiveService` | Mercurial clone/push/pull | 🔴 High |
| `CrdtFwdataProjectSyncService` | FwData ↔ CRDT bidirectional sync | 🔴 **HIGHEST** |
| `SyncHostedService` | Background job orchestrator | 🟡 Medium |
| `ProjectLookupService` | Finds/validates projects | 🟢 Low |

---

## 🔴 CRITICAL FILE: `Services/CrdtSyncService.cs`

This is surprisingly simple - it just calls `dataModel.SyncWith()`:

```csharp
public async Task SyncHarmonyProject()
{
    var lexboxRemoteServer = await httpSyncService.CreateProjectSyncable(...);
    var syncResults = await dataModel.SyncWith(lexboxRemoteServer);
    if (!syncResults.IsSynced) throw new InvalidOperationException("Sync failed");
}
```

**But if this fails silently, users lose data.** Always check:
- `syncResults.IsSynced` 
- `syncResults.MissingFromLocal` / `MissingFromRemote`
- Network errors in logs

---

## 🔴 CRITICAL FILE: `Services/SendReceiveService.cs`

Wraps Mercurial operations via `SendReceiveHelpers`:

```csharp
public async Task<LfMergeBridgeResult> SendReceive(FwDataProject project, string? projectCode, ...)
public async Task<LfMergeBridgeResult> Clone(FwDataProject project, string? projectCode)
public async Task<int> PendingCommitCount(FwDataProject project, string? projectCode)
```

### Landmines 🚨

1. **Stuck Mercurial locks**
   - Check `Mercurial/` for `.hg/wlock` or `.hg/lock` files
   - Can cause all S/R operations to hang

2. **FdoDataModelVersion mismatch**
   - FwHeadless must match FieldWorks version
   - See `FwHeadlessConfig.FdoDataModelVersion`
   - Wrong version = corrupted data

3. **Auth failures are silent**
   - Check `HttpClientAuthHandler.cs` for token issues
   - Logs may not clearly indicate auth problems

4. **Untracked files in the project folder**
   - Send/Receive only ever adds to `ConfigurationSettings/`, `SharedSettings/` and `WritingSystemStore/`, then commits whatever is there. `SendReceiveHelpers.RemoveDeletedSettings` clears deletions from the first one
   - Never purge untracked files: the `.fwdata` file itself is one

5. **An interrupted Send/Receive leaves an old `.fwdata` file**
   - LfMergeBridge merges or updates the split files in hg first, and rebuilds `.fwdata` from them afterwards
   - `RecoverInterruptedSendReceive` notices that by `.hg/unfinished-send-receive`, an uncommitted merge, a half-done update, or a `.fwdata` that is missing or cut short, and rebuilds the file. Call it at the start of every sync, before anything is saved to FwData: what isn't committed gets lost
   - Uploaded files are committed at any time, so a new revision doesn't mean that the `.fwdata` file was committed

4. **Media folder**
   - Never use `LangProject.LinkedFilesRootDir` or `AbsoluteInternalPath` here: the folder may be on a user's computer
   - Use `MediaFilePath.LinkedFilesFolder`, or `IMediaAdapter.LinkedFilesFolder` in code shared with FW Lite

---

## 🔴 The Real Complexity is in FwLite

Most of the dangerous sync logic lives in `backend/FwLite/FwLiteProjectSync/`:
- `CrdtFwdataProjectSyncService.cs` - The actual sync algorithm
- See `backend/FwLite/AGENTS.md` for detailed documentation

FwHeadless is mainly orchestration; the sync logic is shared with FwLite.

---

## Configuration

### Key Config Options (`FwHeadlessConfig.cs`)

```csharp
public class FwHeadlessConfig
{
    public string HgWebUrl { get; set; }           // Mercurial server URL
    public string FdoDataModelVersion { get; set; } // Must match FW version!
    // Auth settings for LexBox API
}
```

`FwLiteProjectSync__RepeatFieldWorksMergesInCrdt` (`FwLiteProjectSyncConfig`) is off until few apps are left that can't read a merge.

### Environment Settings

- `appsettings.json` - Base configuration
- `appsettings.Development.json` - Local dev overrides

---

## Common Issues & Solutions

### "Sync stuck / not running"

1. Check `SyncHostedService` logs
2. Look for Mercurial lock files
3. Verify LexBox server is reachable
4. Check project exists in database

### "Data not appearing in FieldWorks"

1. Is CRDT → FwData sync working? Check logs for `CrdtFwdataProjectSyncService`
2. Is Mercurial commit happening? Check `SendReceiveService` logs
3. Did FW user do Send/Receive?

### "Data not appearing in LexBox"

1. Is FwData → CRDT sync working? Check logs
2. Is CRDT → LexBox sync working? Check `CrdtSyncService` logs
3. Check for auth errors in `HttpClientAuthHandler`

### "Mercurial errors"

1. Check for lock files in `.hg/`
2. Verify `HgWebUrl` is correct
3. Check auth credentials
4. Look at Mercurial extension logs

---

## Testing

### Unit Tests

`SyncWorker` is tested in `Testing/FwHeadless/Services`: `SyncWorkerTests` checks the order of the steps with a mocked merge, `SyncSimulation` runs real merges on real files and fakes only Send/Receive, Lexbox and media. The sync logic is tested in:

```bash
dotnet test ../FwLite/FwLiteProjectSync.Tests
```

### Integration Testing

1. Set up local Mercurial server (see `hgweb/`)
2. Create test FwData project
3. Run FwHeadless against it
4. Verify sync in both directions

### Key Test Files

- `FwLiteProjectSync.Tests/Sena3SyncTests.cs` - Uses real FwData
- `FwLiteProjectSync.Tests/SyncTests.cs` - Sync algorithm tests

---

## Important Files

| File | Purpose |
|------|---------|
| `Program.cs` | Entry point, sets up DI |
| `FwHeadlessKernel.cs` | Service registration |
| `FwHeadlessConfig.cs` | Configuration model |
| `Services/CrdtSyncService.cs` | CRDT ↔ LexBox sync |
| `Services/SendReceiveService.cs` | Mercurial operations |
| `Services/SyncHostedService.cs` | Background job runner |
| `HttpClientAuthHandler.cs` | Auth for LexBox API |
| `LexboxFwDataMediaAdapter.cs` | Media file handling |

---

## Debugging Tips

1. **Enable detailed logging** in `appsettings.Development.json`
2. **Use a dry-run sync** (`SyncDryRun`/`ImportDryRun`) to see what sync would do without applying
3. **Check ProjectSnapshot** - if it's wrong, sync will be wrong
4. **Compare CRDT and FwData states** manually when debugging
5. **Mercurial log** (`hg log -v`) shows commit history

---

## Getting Help

- Most sync logic documentation is in `backend/FwLite/AGENTS.md`
- Study `Sena3SyncTests.cs` for real-world sync scenarios
- When in doubt, add logging and trace through the sync flow
