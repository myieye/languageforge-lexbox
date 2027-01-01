# FwLite (FieldWorks Lite)

Lightweight FieldWorks application for dictionary editing with CRDT-based sync.

## ⚠️ CRITICAL: This is High-Risk Code

**This area contains the most critical and challenging code in the repository.** Changes here can cause:
- **Data loss** in FwData (FieldWorks) projects
- **Sync corruption** between CRDT and FwData
- **Silent failures** that users won't notice until data is lost

**Before making changes:**
1. Read the relevant section below thoroughly
2. Understand the sync flow end-to-end
3. Identify which tests cover the affected area (run a targeted selection when the work is done — see the root `AGENTS.md` Testing section)
4. Test with real FwData projects, not just unit tests

---

## Quick Start

```bash
# Run FwLite Web (typical workflow)
task fw-lite-web   # from repo root

# Fast inner loop: FwLiteShared builds in seconds and regenerates the viewer's TS types
dotnet build backend/FwLite/FwLiteShared/FwLiteShared.csproj
# One MAUI head (~40 s Windows, ~80 s Android). BuildAndroid=false skips restoring the Android TFM.
dotnet build backend/FwLite/FwLiteMaui/FwLiteMaui.csproj -f net11.0-windows10.0.19041.0 -p:BuildAndroid=false -clp:ErrorsOnly
dotnet build backend/FwLite/FwLiteMaui/FwLiteMaui.csproj -f net11.0-android -clp:ErrorsOnly
```

Batch edits before a head build. `dotnet build` takes one project: build the csproj, never the folder.

### Test timings

Observed in agent sessions; plan around them.

| Run | Minutes |
|---|---|
| `LcmCrdt.Tests` whole project (~720 tests) | 4 to 9 |
| `Sena3SyncTests` whole class (filter to one or two tests instead) | 9 to 20 |
| `BulkCreateEntriesTest.BulkCreateEntriesPerformance` | ~3.5 |
| One test class, already built, `--no-build` | under 1 |

- Build the test csproj once, then `dotnet test <csproj> --no-build --filter ...` per iteration.
- Anything over 2 minutes goes in `run_in_background`; tell the user it is running.
- `Console.Error` is swallowed under xUnit. Log through `ITestOutputHelper`, or add `--logger "console;verbosity=detailed"`.

### Logs & diagnostics

| App | Log |
|---|---|
| MAUI Windows, MSIX-installed | `%LOCALAPPDATA%\Packages\<PFN>\LocalState\app.log` (+ `app1.log`) |
| MAUI Windows, Debug or portable (unpackaged) | `app.log` in the working directory, or next to the exe when launched from System32 |
| Any MAUI | override the folder with env `FwLiteMaui__BaseDataDir` (`FwLiteMauiConfig.cs`) |
| FwLiteWeb | `./fw-lite-web.log` in its working directory (`FwLiteWeb:LogFileName`) |
| Android | `adb logcat -d -t 200 \| grep DOTNET` (console logging lands under the `DOTNET` tag) |

To read a log file, open `tools/log-browser.html` in a browser and drop the file(s) on it: filter by level and category, per-day summary, text search.

Two MAUI data folders (`FwLiteMauiConfig.cs`): `BaseDataDir` holds app-local state only (logs, auth cache, settings file) and is deleted when an MSIX install is uninstalled. Projects, media and failed syncs live in the folder `FwLiteMauiConfig.ResolveProjectDataDir()` returns (override with env `FwLiteMaui__OverrideProjectDataDir`), which is `C:\ProgramData\SIL\FieldWorks Lite\<profile folder>\` on MSIX (the `C:\Users\<name>` folder name, which survives account renames) and `BaseDataDir` elsewhere. In code, read the folder in use from `LcmCrdtConfig.ProjectPath`, not `ResolveProjectDataDir()`: a failed migration falls back to `BaseDataDir`.

Isolated Windows launch (scripted QA, no real data): `FwLiteMaui.exe --start-url /` skips the saved last page; env `FwDataBridge__ProjectsFolder` replaces the registry FieldWorks projects folder. A second launch with the same `BaseDataDir` is handed to the running app and exits (`SingleInstance.cs`), so give each instance its own.

## Testing on Android (agents)

No emulator running? Start one yourself — don't ask. `emulator -list-avds` (try `$ANDROID_HOME/emulator/`, `$LOCALAPPDATA/Android/Sdk/emulator/`, etc.) → pick an `fwlite_*` image → launch in background with `-no-snapshot-load -no-boot-anim` → wait until `adb -e get-state` is `device` and `sys.boot_completed` is `1` → `task android-emulator-dev`. Physical device fallback: `task android-dev`. Drive UI with `adb -e shell input tap/swipe` + `adb -e exec-out screencap -p > path.png`.

## Generated Types (TypeScript)

The frontend viewer uses TypeScript types and API interfaces generated from .NET using **Reinforced.Typings**. These are automatically updated when you build the **FwLiteShared** project (or any project that depends on it like `FwLiteMaui` or `FwLiteWeb`).

```bash
# To manually update generated types:
dotnet build backend/FwLite/FwLiteShared/FwLiteShared.csproj

# Verify types are committed (also runs in CI):
task fw-lite:has-stale-generated-types
```

The configuration for this lives in `FwLiteShared/TypeGen/ReinforcedFwLiteTypingConfig.cs` and `FwLiteShared/Reinforced.Typings.settings.xml`. The `index.ts` barrels under `generated-types/` are hand-maintained: add an export when you add an event or service. A new `[JSInvokable]` method on `MiniLcmJsInvokable` also needs a stub in `frontend/viewer/src/project/demo/in-memory-demo-api.ts`, or svelte-check fails late.

> **.NET 11 preview note:** Reinforced.Typings 1.6.7 has no net11 tool, so `FwLiteShared.csproj` forces its net10 `rtcli` and patches the tool's runtimeconfig to run on the net11 runtime (`_RtPatchToolRuntimeConfig` target). It's self-contained — no env vars needed. Delete `RtForceTargetFramework` + that target once the package ships a net11 tool.

⚠️ **`[JSInvokable]` methods must not have optional/defaulted parameters (nor a `CancellationToken`).** The generated TS marks them optional (`arg?`), but that's a lie: Blazor JSInterop requires JS to pass every parameter, and can't marshal a `CancellationToken` — so JS callers break at runtime. If a server-side (REST) caller needs cancellation or an extra arg, add a separate **non-`[JSInvokable]`** overload for it (see `AuthService.SignInWebView`).

## Project Structure

| Directory | Priority | Purpose |
|-----------|----------|---------|
| `MiniLcm/` | 🔴 Critical | Core dictionary API - entries, senses, definitions. Model decisions here affect everything. |
| `LcmCrdt/` | 🔴 Critical | CRDT implementation for sync. Performance bottlenecks live here. |
| `FwDataMiniLcmBridge/` | 🔴 Critical | Bridge to FieldWorks. **Data loss risk if bugs here.** |
| `FwLiteProjectSync/` | 🔴 Critical | Sync logic between CRDT and FwData. **Most complex code.** |
| `FwLiteMaui/` | 🟡 Medium | .NET MAUI desktop/mobile app |
| `FwLiteWeb/` | 🟡 Medium | ASP.NET Core web host |
| `FwLiteShared/` | 🟢 Low | Shared utilities |

## Architecture

```mermaid
flowchart TD
    MAUI[FwLite MAUI] --> ML[MiniLcm<br/>Core API - IMiniLcmApi]
    WEB[FwLite Web] --> ML
    
    ML --> CRDT[LcmCrdt<br/>SQLite DB]
    ML --> BRIDGE[FwDataBridge<br/>FwData XML]
    
    CRDT --> SYNC[FwLiteProjectSync<br/>Syncs between them]
    BRIDGE --> SYNC
    
    style CRDT fill:#f9f,stroke:#333
    style BRIDGE fill:#f9f,stroke:#333
    style SYNC fill:#ff9,stroke:#333
```

**Note:** Two implementations of `IMiniLcmApi` exist - LcmCrdt (SQLite) and FwDataBridge (FwData XML). FwLiteProjectSync syncs between them.

---

## 🔴 CRITICAL AREA: Adding Features to MiniLcm Model

When adding a new field/property to the model (Entry, Sense, etc.):

### Step-by-Step Checklist

1. **Add to `MiniLcm/Models/`** - The core model class
   - Add property with appropriate type
   - Add to `Copy()` method
   - Add to `GetReferences()` if it references another entity
   - Add to `RemoveReference()` if it can be orphaned

2. **Add to `LcmCrdt/Objects/`** - The CRDT entity mirror
   - Mirror the property exactly
   - Add to entity configuration in `LcmCrdtDbContext.cs`

3. **Create Change class in `LcmCrdt/Changes/`**
   - For new fields: use `JsonPatchChange<T>` (simplest)
   - For complex operations: create dedicated change class
   - **MUST** register in `LcmCrdtKernel.cs` → `ConfigureCrdt()`

4. **Update `CrdtMiniLcmApi.cs`**
   - Implement read/write for the new field
   - Consider: does this need a new API method?

5. **Update `FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.cs`**
   - Map to/from LCM (FieldWorks) data structures
   - This is ~1700 lines - search for similar fields

6. **Update Sync helpers in `MiniLcm/SyncHelpers/`**
   - Add diff logic for the new field
   - **CRITICAL**: sync bugs here cause data loss

7. **Add tests**:
   - `MiniLcm.Tests/` - Base test class for API behavior
   - `LcmCrdt.Tests/` - CRDT-specific tests
   - `FwLiteProjectSync.Tests/` - Sync round-trip tests

A whole new entity type (like `Sense` or `ExampleSentence`) is major work: follow the pattern of `Sense` through every step above, plus Create/Update changes in `LcmCrdt/Changes/`, API methods on both `IMiniLcmApi` implementations, and a sync helper in `MiniLcm/SyncHelpers/`. Easy to miss, because it compiles without them:

- `ProjectSnapshot`, `TakeProjectSnapshot`, `ProjectImporter`, `ResumableImportApi`, `CrdtFwdataProjectSyncService.SyncInternal`. Snapshots from before the type have none: that must read as empty, not as deleted.
- The wrappers: validation, write normalization, notify, `RecordingMiniLcmApi`, `WriteIgnoringMiniLcmApi`.
- `EntryFakerHelper`, `UseChangesTests.GetAllChanges`, the blank project template and the sena-3 files.
- `HistoryService`, `ActivityChangeInfoResolver`, and in the viewer the activity summary, diff rows and `plugin-api-adapter.ts` (an older plugin leaves the new field out: that means unchanged).

### ⚠️ Performance Warning

CRDT change classes can cause **multiple database hits per change**. If adding complex operations:
- Profile with realistic data (1000+ entries)
- Consider batching in `AddChanges()` instead of `AddChange()`
- Check `LcmCrdt/QueryHelpers.cs` for optimization patterns

---

## 🔴 CRITICAL AREA: CRDT Sync

### Known Issue: Auto-Download Stops

The app can enter a state where it stops automatically downloading changes from other users. This is a P1 bug (see issue lb-8mg). If you discover the cause, file an issue immediately.

### Key Files for Sync

- `LcmCrdt/RemoteSync/` - Server communication
- `LcmCrdt/Data/DataModel.cs` - Core CRDT operations (from SIL.Harmony)
- `FwLiteProjectSync/CrdtFwdataProjectSyncService.cs` - CRDT ↔ FwData sync

### Sync Flow

```mermaid
flowchart LR
    USER[User edits] --> CRDT[CrdtMiniLcmApi]
    CRDT --> ADD[AddChange]
    ADD --> DM[DataModel]
    DM --> SYNC[SyncWith]
    SYNC --> SERVER[Server]
    SERVER --> CLIENTS[Other clients]
```

---

**User docs promise:** device ↔ Lexbox sync runs by itself (after each edit, on project open, on server push), and a field edited on both sides keeps the FieldWorks Classic value. Change either? Update `docs/site/fw-lite/how-sync-works.mdx`, `docs/site/src/components/SyncExplainer/syncScenarios.ts`, `docs/site/lexbox/fw-lite.md` and `docs/site/technical/sync/` in the same PR.

Sync triggers: local edit (`MiniLcmJsInvokable.OnDataChanged`, and `LocalMiniLcmRoutes` for the web API), project open (`ProjectServicesProvider`), `OnProjectUpdated` push and listener (re)connect (`LexboxHubConnection`), listener restart after a successful sync (`SyncService.ExecuteSync`), 5-minute `PushListenerRecoveryService`. `BackgroundSyncService` runs them one at a time; a project already waiting for its sync isn't queued again. `SafeExecuteSync` swallows exceptions; statuses are `NoServer`, `NotLoggedIn` (reported before `Offline`), `Offline`, `UnknownError`.

## 🔴 CRITICAL AREA: FwData ↔ CRDT Sync

**This is where data loss happens.** The sync between CRDT (SQLite) and FwData (FieldWorks XML) is the most complex code.

### Key File: `FwLiteProjectSync/CrdtFwdataProjectSyncService.cs`

This orchestrates the bidirectional sync:

```csharp
// Simplified flow:
1. Get FwData current state
2. Get CRDT current state  
3. Get ProjectSnapshot (last known synced state)
4. Diff: FwData vs Snapshot → changes to apply to CRDT
5. Diff: CRDT vs FwData → changes to apply to FwData
6. Apply changes to both sides
7. Save new ProjectSnapshot
```

### Landmines 🚨

1. **ProjectSnapshot must be regenerated from CRDT after sync**
   - See comment about issue #1912 in the code
   - If snapshot is generated from wrong source, future syncs will be wrong

2. **Order of sync operations matters**
   - CustomFieldDefinitions → WritingSystems → Publications → PartsOfSpeech → SemanticDomains → ComplexFormTypes → VariantTypes → MorphTypes → Entries → ReversalEntries
   - Entries depend on the others; sync them after those
   - Reversal entries go one way, FieldWorks → CRDT, and come last: the entry sync still deletes senses they link to.
     An index that can't be read keeps its entries in the CRDT (`FwDataMiniLcmApi.ReadReversalEntries`)

3. **Complex forms and variants sync is two-phase**
   - `SyncWithoutComplexFormsAndComponents` first
   - `SyncComplexFormsAndComponents` second
   - Because the links reference entries that may not exist yet
   - Removed links always go before new ones: a new link can close a loop, or repeat an old one, until that is gone, and the CRDT then drops it for good
   - FieldWorks refuses some loops through a sense that the CRDT accepts: ask `FieldWorksRefusesLink` before adding a link in FwData

4. **FwData save is explicit**
   - `fwdataApi.Save()` must be called after changes
   - Missing this = data loss

5. **Null `CustomFields` is not empty `CustomFields`**
   - Null means "not known" (an older record or plugin, or a bridge that doesn't read them): nothing is written. Empty means "no values": the other side's are cleared
   - So never replace null with an empty map on an object that is on its way in. Stored CRDT objects always have a map
   - The one exception is the snapshot: `CustomFieldsSync` gives an old one empty maps, so that its first sync adds all of FieldWorks' texts

6. **Custom field definitions go one way, FwData → CRDT, and first** (`CustomFieldsSync`)
   - If the CRDT lacks a field, all its texts look cleared there. So texts of a field that the CRDT gets in this sync are taken out of the snapshot first: then all of FieldWorks' texts are new. That also repairs a field that was deleted in the CRDT
   - A field with texts that neither FwData nor the snapshot has (an older backup was accepted) stops the sync. Only one that the snapshot has was deleted in FieldWorks
   - If the fields still differ after that, the sync throws before it writes to FwData; never soften that

7. **Never merge an incomplete CRDT model**
   - A change that this version can't read or apply is skipped, and looks undone. `ServerNeedsUpdateException.ThrowIfNeeded` stops the merge, before it starts and again before `Save()`

### FLEx reparents objects, guid-intact

Assume any object owned by an entry or sense can show up under a different parent with the same id. Sync must apply that as a move, never a delete plus create. FLEx features that do it:

- **Merge Sense into...**: the merged sense's examples, pictures and subsenses move to the surviving sense.
- **Merge with entry...**: senses move to the surviving entry.
- **Move Sense to a New Entry**, promote/demote: senses move.
- Drag-and-drop in the entry editor moves an item of an owning sequence to another owner of the same field (`SliceTreeNode.OnDragDrop` → `MoveOwnSeq`), so likely examples and pictures too.

Merges are the exception: `MergeSync` repeats them on the other side with that side's own merge, before the ordinary diffs see them as moves and a delete. A delete would take along what only the other side knows is in there: allomorphs, pronunciations and text links in FieldWorks, comments and new senses in the CRDT. For merges made in FieldWorks that is off by default (`FwLiteProjectSyncConfig.RepeatFieldWorksMergesInCrdt`): older apps can't read a merge. Then `WithWhatLiteChangedInMerged` takes along what Lite changed in the merged one since the last sync, by giving the first diff both sides as if that had been there before. What arrives after that sync, and new links, go along in `NewInMerged`, after the first diff. The server remembers those merges in the local state of its CRDT (`FieldWorksMergeStore`), not in the history. The sync writes to a fork, from which only commits come back, so `SyncWorker.CopyMergesOfFieldWorks` copies them. One that somebody in FW Lite deleted or restored is forgotten: then it is an ordinary delete or word again. Writing moves and a delete beside the merge doesn't solve that: an undo then leaves links where they were moved, and never reaches those apps. FieldWorks leaves no record of a merge, so `MergedEntries.Find` recognizes it by where the senses, examples and pictures went. The CRDT's are the deleted objects with a `Merged` that the snapshot still has. FieldWorks's delete of something that Lite merged into isn't passed on: it is created again. A new kind of object that points at entries or senses, or is stored in them, also needs a line in `MergedEntries.ApplyTo`, or the first diff deletes it. A new text of entries or senses needs one in `MergedTexts`, or an edit of the merged one is lost.

Sync supports moving senses, examples, pictures and translations. FLEx itself can't move a translation, but Send/Receive can: when Chorus merges a moved sense with an edit in it, both entries keep the sense, and `FixFwData` gives one of two equal ids a new one. So an example can come with a new id and its translation with the old one. FieldWorks can have a translation in only one example, so before the second diff `RepeatedTranslationIds` gives one that is in two examples of the CRDT another id.

On CRDT a picture is part of its sense's row, so a picture move is a remove plus a same-id create carrying the data as of the sync. An edit or delete another client made to the picture under its old sense doesn't follow it, and two concurrent moves leave it in both senses. Fixing that needs one change that edits both senses (harmony#48); FW Lite can't reparent a picture yet, so it can't happen today.

### Concurrency model: CRDT forgives, FwData doesn't

Sync applies a diff of the stale last-synced snapshot vs current FwData onto CRDT, but a diff of live FwData vs live CRDT onto FwData. So a change reaching CRDT can be invalid (another client deleted or reparented its target since the snapshot), while a change reaching FwData is never stale. That's the point of a CRDT: it merges conflicting intent (delete-wins, etc.); FwData has no conflict resolution and must not fake one.

Hence the `Submit*` write variants. Sync calls a `Submit*` where the plain method would throw on a concurrency-produced state — a `Create*`/`Update*` that reads back a deleted target, or a guard like `MoveExampleSentence`'s target-sense check. On CRDT the `Submit*` drops that and records the intent (delete-wins resolves it); on FwData it forwards to the strict method. Where the plain method is already tolerant (deletes), sync calls it directly — no variant.

So: add a `Submit*` only when the plain path throws on concurrency, route sync through it, keep the plain method strict. Never fix a sync wedge by weakening a strict method or making FwData forgiving. `CreateEntry` is the exception: sync needs the created entry back, so it passes `CreateEntryOptions.ForSync` to accept ids already in use.

### Testing Sync

The gold standard is `FwLiteProjectSync.Tests/Sena3SyncTests.cs` which uses a real FwData project. Run the one or two tests that cover your change, in the background, once the work is done; the whole class takes 9 to 20 min.

```bash
dotnet test backend/FwLite/FwLiteProjectSync.Tests/FwLiteProjectSync.Tests.csproj --filter "FullyQualifiedName~Sena3SyncTests.DryRunSync_MakesNoChanges"
```

To debug a sync bug: reproduce it in `FwLiteProjectSync.Tests/`, then run a dry-run sync (`SyncDryRun`/`ImportDryRun`, recorded via `RecordingMiniLcmApi`) to see the changes it would make before stepping through `CrdtFwdataProjectSyncService.Sync()`.

### One edit is saved whole or not at all

An `Update*(before, after)` writes a commit per step. Wrap such a method in `HarmonyChangeWriter.SaveTogether`, or an error, a kill or a sync between two steps leaves half of the edit. Inside it every `LcmCrdtDbContext` shares one connection, so later steps see earlier ones; don't run steps in parallel, don't catch a failed write, and don't take `DataModel.LockForTransaction` again (it throws). Read what the method returns inside it too, so that a method that throws has saved nothing. Use `SavedTogether` for it in `MiniLcmApiNotifyWrapper` too, or a failed save makes the viewer load the word again and what was typed is gone.

---

## Adding a New Harmony Change

### Step-by-Step

1. Create change class in `LcmCrdt/Changes/`
   - Extend `CreateChange<T>` or `EditChange<T>`
   - See `CreateComplexFormType.cs` for create example
   - See `JsonPatchChange.cs` for simple field updates

2. Register it by listing it in a new model version in `LcmCrdt/LcmCrdtKernel.cs` → `ConfigureCrdt()` (never edit a released version)
   ```csharp
   .Add(3, "My feature", v => v.Change<MyNewChange>())
   ```

3. Add test in `LcmCrdt.Tests/Changes/UseChangesTests.cs`

4. If it stores anything another entity owns, read "Data copied from another entity" below

**A new value in a fixed list** (an enum that a change can hold), or any other content that released apps can't read, also needs a new model version. It must list every change type that can hold the value, patches included: without the version, older apps stop syncing. `FixedListsInChangesTests` fails when an enum changes. FwHeadless doesn't merge a project that has a change it can't read (new types included), because the merge would undo it in FieldWorks. So deploy it before the apps, and never remove a change type or give out a build with one that may not be released: a project that has such a change stays blocked, and nobody can unblock it.

### ⚠️ JSON Serialization Rules

Constructor parameter names **must match** property names (camelCase → PascalCase):

```csharp
// ❌ Wrong - userName doesn't match Name
public MyChange(string userName) { Name = userName; }

// ✅ Correct - name matches Name  
public MyChange(string name) { Name = name; }
```

### ⚠️ Handle Deleted References

Changes may reference deleted objects (due to sync timing). Always check:

```csharp
if (entity?.DeletedAt is not null) return;
```

### ⚠️ Handle Merged References

An entry or sense that was merged into another one is deleted, with `Merged` saying where it went and what the merge moved. Only `Merge:`, `UndoMerge:` and `DeleteWithMerged:` are stored. All else is emitted (`LcmCrdt/Changes/Dynamic/`), so it is worked out again when an older commit arrives.

- **A merge, its undo and a delete say what their author knew.** `Merge:` stores `Included`: what was merged into the two entries, and into the senses it combines or edits, directly or through others, at that moment (`EntryMerge.AllMergedInto`). If something else was merged into the source, or into the target when the merge chooses a text for that, it does nothing: the texts chosen there have what the author's lack. `UndoMerge:` stores `IntoId`, and does nothing when the entry or sense is merged into something else by then. Its `Included` protects the texts of a merge that came since, and names only direct ones. A delete of something that has others merged into it is a `DeleteWithMerged:` with its `Included` (`EntryMerge.Delete`). Merges that a delete doesn't name are undone, because its author still saw the other word. Write none of them without that.
- **A merge also names the commits its author had seen** of all those entries and senses (`SeenCommits`, `MiniLcmRepository.GetCommitsThatEdited`). Replay ignores it. It is the only thing that tells a text the author left out from one that came too late, and it can't be added later. Per commit and not per device (`SyncState`), because a device can have a later commit of somebody and lack an earlier one. A commit of a newer app that this one can't read completely isn't named.
- **The texts chosen for a merge, and what takes them back, are inside the change** (`Edits`), so they are only applied when the merge or undo is. An app that can't read or apply one of the edits leaves the whole change until it is updated. A model version that changes how a type applies that can be in there (patches, `SetPartOfSpeechChange`, `RemoveVariantTypeChange`, `AddVariantTypeChange`) must list `Merge:` and `UndoMerge:` too: an upgrade looks only at the type of the outer change.
- **A change that names an entry or sense** resolves the id with `context.FollowMerges(id, new MovedByMerge(EntityId))` first, so that what someone adds offline goes to the remaining one, and comes back with an undo.
- **A new kind of object that points at one** needs a line in `MergeChange.MoveContents`, `FollowMergesChange` and `ReturnFromMergeChange`. Without it, the merge deletes the object with the merged entry.
- **What is stored inside an entry or sense** (pictures, domains, publications, complex form types) is passed on by `MergeReactions`, also when it changes later. `FromMerged` tells what the remaining one only has through merges. A change that adds such an item removes it from there, because from then on somebody gave it, and an undo leaves it.
- **A new text that can be chosen in a merge** goes in `EntryDiffToUpdate`/`SenseDiffToUpdate` and in `EntryMergeUndo`, which puts back the texts. `EntryMerge` builds the changes of a merge.
- **`DeletedAt` keeps the time of the first delete,** in the setter. What was deleted with its entry has the same time as that, and an undo brings only that back.
- In FwData, `LexEntryMerge` is the only place that calls liblcm's `MergeObject`: it does what that needs before and after.

### ⚠️ Data copied from another entity needs a dynamic change

If an entity stores data that another entity owns, a copy of its fields (a semantic domain on a sense, a complex form type on an entry) or a value derived from it (a component's headword, the entry of a component's sense), the copy has to stay in sync through replay. Every client replays history, so updating it in API or sync code isn't enough.

1. **Copy from current state.** A change that copies reads the source from the context when it applies (`context.GetLiveCopy<T>(id)`, or `GetLiveReference` for a semantic domain, whose description stays off senses), never from its payload, which is the author's possibly stale view.
2. **React when the source changes.** `LcmCrdt/Changes/Dynamic/CopiedDataReactions.cs` registers a reaction per source type: it finds the holders (`GetObjectsReferencing`) whose copy differs and emits a change that refreshes it. A new kind of copy gets a reaction there. Edit the holder in place: replacing it with a new entity brings it back after someone deletes it, and fails syncs when a late commit stops the creation.
3. **Refresh on restore.** Nothing refreshes the copies of a deleted holder. Entries and senses do it themselves in the reaction to their restore, so a restore only has to clear `DeletedAt`; a new kind of holder needs the same. Links have no such reaction: restore one by adding a new link.
4. **Reference what you copy.** The holder's `GetReferences` lists the source, so a delete removes the copy and the reaction can find the holder. A link to a sense always names the entry the sense is in: never write a change to move a link, and find a link by its sense, because FwData or a project snapshot can still have it under the old entry.
5. **Emit from `ApplyChange` only to translate a retired change type, or for one act of a user with many results.** The first moves it onto the entity that now owns its data, like the legacy `*SensePictureChange` types. The second is merging: every device works out for itself what goes along, also what the author didn't know. Any other new change that wants to emit usually means the model stores something twice: fix the model instead.

A reaction, or a change to one, changes how history replays: add a major model version in `LcmCrdtKernel.ConfigureCrdt` and update `DataModelSnapshotTests.VerifyReactions`. Dynamic change types live in `LcmCrdt.Changes.Dynamic` and aren't listed in a model version, because they're never stored. Test the way it fails: change the source after the copy exists, assert the copy, and check that `RegenerateSnapshots()` arrives at the same state (`LcmCrdt.Tests/Changes/CopiedDataTests.cs`). A read that joins the source live doesn't make a stale copy harmless: snapshots, history and FwData sync read the stored copy.

### ⚠️ Homograph numbers have one owner

`HomographReactions` numbers homographs in the replay, as LibLCM does and on the same occasions. Nothing else works a number out: an app only writes one that came from FieldWorks.

- **A new entry** is authored without a number. Only an import stores FieldWorks' numbers in the create, and those stay as they are, also when they are wrong.
- **A number that the sync writes is taken as it is,** and later renumbering keeps that order: FieldWorks users can choose it.
- **Entries are found by key** (`HomographGroup.LookupKeys`, stored with each snapshot). Other keys need a major model version.
- **The sync compares groups, not entries** (`HomographSync`): a number means nothing without those of the others, and each side can have more or fewer of them. It groups by the writing system FieldWorks numbers by. Then both sides agree after one sync.
- **Changes by apps from before** (`AuthoredModelVersion` below `HomographsModelVersion`) replay as they did, so an upgrade changes no number.

---

## 🚨 linq2db and timestamps

linq2db wraps every SQLite timestamp comparison in `strftime('...%f', ...)` — millisecond precision, not configurable. Never filter or compare commit timestamps through `ToLinqToDB()`; use EF for those predicates (full-precision TEXT comparison, like Harmony's own `CrdtRepository`). `OrderBy` on a timestamp column is safe. See `SnapshotAtCommitService.DeleteCommitsAfter`.

## 🚨 Harmony Projected Tables (`LcmCrdtDbContext`)

`LcmCrdtDbContext` DbSets (`Entries`, `Senses`, etc.) are Harmony's **projected snapshot tables**. They contain only the latest, **un-deleted** state.

- ❌ **Do NOT** add `DeletedAt is null` filters when querying these DbSets — soft-deleted rows are never present. The `DeletedAt` column exists on the entity types (it's used inside Change classes during change application — see above), but the projection drops deleted rows entirely, so filtering on it is dead code that misleads readers.
- ⚠️ SQLite triggers on the `ReversalEntry` table fill `ReversalEntrySense` (sense → its reversal entries). EF rebuilds a table for many alterations, which drops its triggers without a word: a migration that does this to `ReversalEntry` must create them again (`20261225063426_AddReversalEntries`).
- ✅ If you need deleted history, query the change/commit tables directly (see `HistoryService.cs`, `SnapshotAtCommitService.cs`).

⚠️ A link to a sense (`ComplexFormComponent`, `Variant`) always names the entry the sense is in: `CopiedDataReactions` moves it when the sense moves, on every device. Never write a change to move a link, and find a link by its sense, because FwData or a project snapshot can still have it under the old entry.

---

## Validation

Imperative validation in `MiniLcmApiValidationWrapper` (rules that need an async lookup, so they can't be FluentValidation rules) must throw `FluentValidation.ValidationException` — the same type the validators throw — not `InvalidOperationException`. Otherwise the same rule reports different exception types per code path. Reserve `InvalidOperationException` for genuine "can't happen" data-integrity guards, not user-input validation.

## Exception messages and error logs

Error logs and their exceptions are sent to Mixpanel as error reports (`FwLiteShared/Analytics/ErrorScrubber.cs`). The scrubber can only redact what it can recognize:

- Quote user data in exception messages with single quotes: `$"Project '{code}' not found"`. That covers project names and codes, entry text, writing system codes and filter values. Quoted values, paths, URLs and emails are redacted; anything else is sent as-is.
- In log calls, pass user data as template arguments: `logger.LogError(e, "Failed to open {Project}", code)`. Only the template is sent, never the argument values, except the ids and numbers listed in `AnalyticsErrorLoggerProvider.ReportedArguments`.
- Not reported (`AnalyticsErrorLoggerProvider.ExcludedCategoryPrefixes`): SignalR client logs, EF `Database.Command`, linq2db `DataConnection`, MSAL's `LoggerAdapter`. A failed SQL command shows up only through its exception, so a `catch` that swallows one must `LogError` it to be seen. A push listener that stays down is only in the local log (`LexboxHubConnection` warnings).
- `SqliteException` messages keep the error kind and table/column/constraint names (`ErrorScrubber.ScrubSqliteMessage`), plus `sqlite_error_code` properties. Never put user data in a table, column or constraint name.
- Builds whose version isn't `vYYYY-MM-DD-<sha>` (local builds) send to the debug Mixpanel project, whatever the environment.

---

## Testing Strategy

### When the work is finished:

Run a targeted selection of the tests covering what you changed (root `AGENTS.md` → Testing). For 🔴 critical sync changes that usually includes the relevant `FwLiteProjectSync.Tests` scenarios. `dotnet test FwLiteOnly.slnf` runs everything but is slow — reserve it for when broad signal is genuinely needed.

### Test Categories

| Area | Test Project | Key Tests |
|------|--------------|-----------|
| Model behavior | `MiniLcm.Tests` | `*TestsBase.cs` classes |
| CRDT changes | `LcmCrdt.Tests` | `Changes/UseChangesTests.cs` |
| Sync logic | `FwLiteProjectSync.Tests` | `SyncTests.cs`, `Sena3SyncTests.cs` |
| Round-trip | `FwLiteProjectSync.Tests` | `EntrySyncTests.cs` |

### Writing New Tests

For model additions, add to the `*TestsBase.cs` pattern:
- Base class in `MiniLcm.Tests/`
- Implementations in both `LcmCrdt.Tests/MiniLcmTests/` and `FwDataMiniLcmBridge.Tests/`
- This ensures both implementations behave the same

### Verify snapshots

Tests tagged `Category=Verified` (`task fw-lite:test-verified`) compare against committed `*.verified.*` fixtures and write a `*.received.*` sibling on mismatch. `task fw-lite:accept-snapshots` lists every received file with a diff stat; `-- --apply` promotes them. Review the diff first: a changed fixture is a format change shipped to users.

| Fixture | Regenerated by |
|---|---|
| `LcmCrdt.Tests/Data/MigrationTests_FromScriptedDb.{v1,v2}.*` | `MigrationTests.VerifyAfterMigrationFromScriptedDb` |
| `LcmCrdt.Tests/{Changes/Change,Data/Snapshot}DeserializationRegressionData.{latest,legacy}` | `RegressionDataUpToDate` in `ChangeSerializationTests` / `SnapshotDeserializationTests` |
| `LcmCrdt.Tests/DataModelSnapshotTests.VerifyDbModel` (+ 3 siblings) | `DataModelSnapshotTests` |
| `FwLiteProjectSync.Tests/sena-3-live.verified.sqlite` + `sena-3-live_snapshot` | `Sena3SyncTests.LiveSena3Sync` (writes `sena-3-live.received.sqlite` when CRDT changes) |
| `FwLiteProjectSync.Tests/Snapshots/sena-3_snapshot.<date>` | Nothing: frozen (`FrozenSena3SnapshotsDeserialize`) |

Of the sena-3 snapshot files, a model change only updates `sena-3-live_snapshot`; `LiveSena3SnapshotRoundTrips` checks that it loads and saves unchanged. Before renaming, moving or retyping a property, freeze the old format: `cp FwLiteProjectSync.Tests/sena-3-live_snapshot.verified.txt FwLiteProjectSync.Tests/Snapshots/sena-3_snapshot.YYYY-MM-DD.verified.txt`. Old files drop a property they don't recognize without an error, so also keep reading the old name (like `ExampleSentenceTranslationModifier`) and assert that field in `FrozenSena3SnapshotsDeserialize`.

`sena-3-live.verified.sqlite` stores applied migration ids in `__EFMigrationsHistory`. When it already records a migration, keep that migration's id and patch the fixture; renaming or re-adding the migration breaks the fixture.

## Further reading

- `FwLiteMaui/Platforms/README.md`: verified Windows (MSIX, restart) and Android (Play in-app update) API gotchas.
- `backend/FwLite/testing/README.md`: end-to-end Windows auto-update test harness (`task fw-lite:test-update`).

