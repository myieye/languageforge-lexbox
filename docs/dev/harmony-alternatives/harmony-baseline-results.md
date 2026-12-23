## Harmony baseline

Date: 2026-12-14. Code: `loro-spike/HarmonyBaseline` (throwaway, not in any solution). SIL.Harmony 0.2.1-rc.498 through `backend/FwLite/LcmCrdt` at `c1c88663a`, .NET 11, Release, same machine as the Loro runs (Ryzen 7 5825U, 39 GB RAM). Synthetic data only, same shape and edit mix as `Gen.cs`. Raw notes, per-size tables and logs were kept outside the repo.

rc.498 (harmony `199b4e1`) is what lexbox develop pins. It predates harmony #181 (filter candidates before grouping snapshots, 2026-12-03) and #186 (cascade deletes from each entity's latest snapshot), which target the delete cost below. Those are in rc.545 and later, so the delete-driven numbers here are likely worse than current Harmony.

### How the data was made

- Project from the blank template (`CreateProjectFromTemplate`, seh / en+pt), then the base entries through `CrdtMiniLcmApi.BulkCreateEntries`, the path an FwData import uses (100 changes per commit).
- Edits: one real LcmCrdt change per commit (`JsonPatchChange`, `CreateSenseChange`, `MoveSenseToEntryChange`, `SetOrderChange`, `DeleteChange`, ...), 4 devices x 5 client ids, built in memory and fed through `ISyncable.AddRangeFromSync` in batches of 1,000, the sync download path. No table is written directly. The only internal access is `Commit`'s protected constructor, through reflection.
- The public API path ran at 65 commits/s on the 1/10 base and 9 commits/s on the full-size base (over 9 hours for 300,000 edits), so it was only used to sample rates.
- One change from `Gen.cs`: after each round every device's clock jumps to the latest one. Without it an edit can be timestamped before the create it depends on, and `AddRangeFromSync` throws and fails the whole sync. Harmony's hybrid clock prevents that on real devices.
- Day batch: 800 commits from two client ids, 400 each, interleaved, with the full edit mix (13 to 17 deletes).

### Sizes measured

Full size with 300,000 edits could not be generated. Each delete scans every current snapshot (below), so generation slowed from 47 to 22 commits/s within the 1/10 run, and full size was heading for more than a day. Measured instead:

- 1/10: 5,000 entries, 30,000 edits (30,394 commits).
- 1/3: 16,667 entries, 10,000 edits. 100,000 edits ran at 9 commits/s and were stopped after 10,000. Three dev servers from other sessions used about 40% of the CPU during these runs, so its times are upper bounds.
- Full size, base import only: 50,000 entries, no edit history. It understates a real project's file size, delete cost and rebuild memory.

### Harmony next to Loro

Limits: peak memory about 300 MB, one day's import 1 s, full rebuild 60 s, cold open 2 s. Memory is process working set; every row is a fresh process; all files were in the OS cache.

| Measure | Loro, full size, full history | Harmony 1/10, 30k edits | Harmony 1/3, 10k edits | Harmony full size, no edits | Harmony vs limit |
|---|---|---|---|---|---|
| File | 171.5 MB | 149.6 MB | 271.0 MB | 711.0 MB | (no limit) |
| Open, process start to ready | 0.59 s | 2.1 s | 2.7 s | 2.2 s | **Fail**, on desktop |
| First page of 50 entries | not measured | 0.46 s | 0.73 s | 0.6 s | |
| Memory after open + first page (steady / peak) | 385 / 555 MB | 139 / 139 MB | 139 / 139 MB | 139 / 139 MB | Pass |
| Import one day, no local edits | 3.2 s, 1,391 MB | 29.5 s, 184 MB | 62 s, 186 MB | 160 s, 186 MB | **Fail** on time, pass on memory |
| Same, 50 unsynced local edits older than the batch | 0.28 s (one device only) | 31.6 s, 191 MB | 56 s, 199 MB | 174 s, 192 MB | **Fail** on time |
| Same, local edits newer than the batch (rewind and replay of 50) | not measured | 31.6 s, 192 MB | 64 s, 206 MB | 189 s, 196 MB | **Fail** on time |
| Batch older than the last ~10,000 commits (rewind and replay of ~10,800) | not measured | 374 s, 358 MB | 1,506 s, 375 MB | no history | **Fail** |
| Full rebuild of snapshots, projected tables and search | 11.6 s, 555 MB | 31 s, 873 MB | 82 s, 1,504 MB | 180 s, 3,066 MB | **Fail** above 1/10, memory fails at every size |
| New device applies every commit | not measured | 30 s + 3 s JSON read, 855 MB | 80 s + 8 s, 1,250 MB | 147 s + 8 s, 2,897 MB | **Fail** on memory |
| Generate: base import | 3 min for everything | 195 entries/s | 58 to 91 entries/s | 36 entries/s (23 min) | |
| Generate: edits | (included above) | 30 commits/s average, 47 falling to 22 | 4.7 to 9 commits/s | not attempted | |

The file splits roughly 42% snapshots, 26% change JSON, 23% projected tables, 8% FTS at full size, base only (301 / 185 / 165 / 57 MB). Each object is stored three times, which is why the base alone is 5.5x Loro's 130 MB. History is cheap by comparison: 30,000 edits added 76 MB at 1/10. The FTS tables grew from 5.8 to 21.1 MB over those edits with the same 5,000 entries, because nothing merges their segments.

The rebuild is `DataModel.RegenerateSnapshots` (deletes snapshots and projected rows, replays every commit, then VACUUM) plus `RegenerateEntrySearchTableAsync`. The real sync sends everything `GetChanges` returns to one `AddRangeFromSync`, so the new-device run does that too.

### Where the time and memory go

- **Deletes.** `SnapshotWorker.MarkDeleted` calls `WhereReferences`, which runs `CurrentSnapshotsQuery` (newest snapshot per entity: all of `Snapshots` joined to `Commits`, grouped by entity) and only then filters on references. Every delete reads every snapshot, and a sense delete pays again for each of its examples. One delete costs about 1.6 s at 1/10 and 11 s at full size. The 14 deletes in the 1/10 day batch take 23 of its 29.5 s.
- **Without deletes** the 1/10 day import still takes 6.6 s for 786 commits: about 2.8 s in the FTS update per touched entry and 1.4 s preloading snapshots.
- **Partial replay is slower than a full rebuild.** Replaying ~10,800 commits from a checkpoint took 374 s at 1/10, while replaying all 30,394 took 30 s. The full rebuild resolves references in memory; the partial replay runs the snapshot scan above for every replayed delete.
- **Base import is superlinear.** 10x the entries took 55x as long. Not profiled.
- **Memory** stays under 210 MB for opening and normal syncs at every size. It only climbs when every snapshot is held in memory: rebuild and first download (0.9 GB at 1/10, 3 GB for the full-size base alone), and long rewinds (375 MB).
- **Open** is about 2 s at every size, mostly EF migrate, model-version check and FTS check rather than data. Loro's 0.6 s did not include opening a read model, so these two numbers are not the same work.

### Not measured

- Full size with edit history, and 1/3 with its full 100,000 edits: generation too slow (see above). The full-size day import (160 s) and rebuild (180 s) are on a project with no history, so a real project would do worse.
- Anything on a phone, and disk-cold opens.
- The first page was loaded by calling `CountEntries` and `GetEntries` directly, not through the viewer's JS bridge.
- The two-device Loro import (3.2 s) ran on a full-history 50,000-entry document; no Harmony run matches that exactly. The closest are 29.5 s on 1/10 with history and 160 s on full size without history.
- The day batches differ in content between sizes (separate random streams), but always 800 commits with 13 to 17 deletes.

### Reproduce

From `loro-spike/HarmonyBaseline` in Git Bash. `measure-all.sh` copies the database fresh for each import run and needs a `sqlite3` CLI with `dbstat` for the size split (set `SQLITE=` to skip it).

```bash
dotnet build -c Release
dotnet bin/Release/net11.0/HarmonyBaseline.dll gen D:/tmp/harmony-baseline-data/5k 5000 30000        # 17 min
API_SAMPLE=2000 ./measure-all.sh D:/tmp/harmony-baseline-data/5k                                     # about 15 min
dotnet bin/Release/net11.0/HarmonyBaseline.dll gen D:/tmp/harmony-baseline-data/16k 16667 10000      # 22 to 40 min
API_SAMPLE=1000 ./measure-all.sh D:/tmp/harmony-baseline-data/16k                                    # about 40 min, 25 of it the old-batch import
dotnet bin/Release/net11.0/HarmonyBaseline.dll gen D:/tmp/harmony-baseline-data/50k-base 50000 0     # 24 min
API_SAMPLE=1000 ./measure-all.sh D:/tmp/harmony-baseline-data/50k-base                               # about 20 min
```

Single steps: `size <db>`, `open <db>`, `import <copy of db> <dir>/day.json none|before|after` (`NODELETES=1` drops delete commits), `rebuild <copy of db>`, `export-all <db> <all.json>`, `fresh <empty dir> <all.json>`, `api-sample <copy of db> <n>`. Each `gen` writes `base/bench.sqlite`, `full/bench.sqlite`, `day.json` and, with edits, `day-old.json`.

### What this means for the Loro no-go

Today's Harmony fails the same limits too, and on import time it fails by more than Loro. A day of edits takes 30 s on a project a tenth the size and 160 s on the full-size base, against Loro's 3.2 s and a 1 s limit; the full rebuild passes only at 1/10. So the 1 s import and 60 s rebuild limits are not things Harmony delivers now, and failing them is no reason on its own to rule Loro out. The memory result still stands: Harmony keeps day-to-day memory at 140 to 210 MB at every size because state lives on disk in SQLite, while Loro needs 555 MB to open and 1.3 GB to merge two devices because the whole document lives in memory. That gap is architectural; Harmony's slowness is mostly one fixable hotspot (each delete scanning every snapshot) plus per-entry FTS updates. So the no-go on Loro as a full-history document per device holds on memory, and the better next step is to fix Harmony's delete path and re-set the limits from these numbers than to keep looking for a replacement on speed grounds.
