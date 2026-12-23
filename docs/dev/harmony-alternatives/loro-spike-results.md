# Loro spike results

Date: 2026-12-14. Plan: `appendix/deep-loro-automerge.md` ("Cheapest spike"). Code: `loro-spike/Desktop` (throwaway, not in any solution). LoroCs 1.19.1 (loro-ffi 1.19.1), .NET 11. Desktop: Windows x64 with 39 GB RAM. Device: Samsung SM-T580 tablet (2016, Android 8.1, 32-bit ARM, 2 GB RAM), a worst case. Synthetic data only.

## Recommendation: no-go

Do not replace Harmony with Loro as planned (one full-history document per project on every device). On a desktop, the large project already uses 555 MB to open and 1.3 GB as soon as it merges edits from two devices, against a 300 MB limit set for phones. On the tablet the same project takes 5.3 s to open, 86 s to rebuild the read model, and 24 s and about 1 GB to merge one day of edits from two devices. The semantics and the sync design both worked, so the ideas are worth borrowing (version-vector sync with contiguous per-replica counters, read-time integrity rules, flag deletes).

A narrower design might still fit: phones hold only a shallow snapshot (state without history) and the server keeps the history. Imports are then cheap (about 150 ms on the tablet), but on the tablet it still misses three limits for the large project: 2.6 s to open, 86 s to rebuild and 429 MB after open. It also costs a fresh 91 MB download whenever a device falls behind the cut-off. It fits at 20,000 entries (1.1 s, 32 s, 248 MB). A newer phone would be faster; none was measured.

## Kill criteria

| Criterion | Result | Desktop | Tablet (full history / shallow) |
|---|---|---|---|
| Cold open over 2 s on a phone | **Fail** | 0.6 s | 5.3 s / 2.6 s |
| Peak memory over about 300 MB | **Fail** | 555 MB to open; 1,341 to 1,391 MB after a two-device merge; 1,591 MB for a history checkout | 642 to 667 MB after open, 947 to 1,167 MB after a two-device merge / 429 MB after open |
| Full read-model rebuild over 60 s | **Fail** | 11.6 s | 86 s / 86 s |
| Importing one day of remote edits over 1 s | **Fail** on full history | 3.2 s | 24 s / not comparable (about 0.15 s for 500 edits from one device) |
| iOS AOT fix taking more than a day | Not tested | | See "Phones". |

Tablet figures are for the 50,000-entry project, memory as resident set size. Desktop memory is working set.

## Desktop measurements

Project: 50,000 entries, 100,000 senses, 150,000 examples (300,000 objects, 1.95M field writes), then 300,000 edits by 20 replica ids on 4 concurrently editing documents (80% field edits, 13% new senses or examples, 5% moves and reorders, 2% deletes). Final: 338,791 objects, 2.44M ops, 199,372 changes (Loro merged some consecutive commits despite a merge interval of 0). Memory is process working set; each row is a fresh process.

| | File | Open | Steady memory | Peak memory |
|---|---|---|---|---|
| Initial import only | 129.9 MB | 0.47 s | 301 MB | 428 MB |
| Full history | 171.5 MB | 0.59 s | 385 MB | 555 MB |
| Shallow snapshot at the latest version (4 concurrent heads) | 164.3 MB | 0.62 s | 514 MB | 675 MB |
| Shallow snapshot after one device merged everything (single head) | 91.2 MB | 0.37 s | 229 MB | 318 MB |

- 172 MB of the full-history peak is the file held in a managed byte array and copied into Rust. LoroCs has no memory-mapped open (`from_snapshot_bytes`) and no `memory_stats`, so the 1.1 MB lazy open that Loro reports could not be reproduced.
- The first shallow snapshot barely shrank: with writers always concurrent, Loro kept every edit and dropped only the initial import. It only cuts history at a version that everything later depends on.
- The synthetic text is random and does not compress (gzip of the file: 117 MB). Real text would make the file smaller. Memory is driven by op, change and container counts, so it should move less.
- Export of a shallow snapshot took 11 to 22 s.

| Operation on the full-history document | Time | Memory after |
|---|---|---|
| Rebuild SQLite read model, one FFI call per object | 11.6 s | 555 MB peak, 121 MB database |
| Rebuild, one deep read per type | 22.3 s | 896 MB peak |
| Import 800 edits from one device, no local edits | 0.12 s | +37 MB |
| Import 800 edits from one device, 50 unsynced local edits | 0.28 s | +130 MB |
| Import 500 edits from a second device, concurrent with the first | 3.2 s | 1,341 MB |
| Import `day.bin` (two devices, 823 changes) | 3.2 s | 1,391 MB |
| Checkout of a mid-history version | 5.7 s | 1,591 MB |

On the single-head shallow snapshot the same two-device import took 12 ms and added 7 MB, and the rebuild took 15 s. That snapshot refuses edits based on older versions (`ImportUpdatesThatDependsOnOutdatedVersion`), so a device that was offline past the cut-off can only merge through a peer that has full history.

The two-device cost does not come from the edit history: on the document with only the initial import it was still 1.9 s and 1,062 MB.

Events worked: one import raised one event listing each changed object map, which is what an incremental projector needs.

A flatter shape (no map per object, keys `guid|field` in one map per type) was worse everywhere: 198.9 MB file, 630 MB to open, 9.8 s and 2,145 MB for the two-device import, and events no longer name the object.

## Hard cases

Three replicas, 200 runs each with random replica ids. Every replica received every other replica's per-commit updates shuffled, with about a third duplicated. All replicas ended with equal version vectors and equal read models in every run.

| Case | Result | Outcome |
|---|---|---|
| Sense moved to another entry while edited elsewhere | Pass | Sense is under the new entry with the new gloss. |
| Entry deleted while a sense is added | Pass | Entry and both senses hidden; the new sense is still in the document and comes back when the entry is undeleted. |
| Concurrent inserts into an ordered list | Pass | Same order everywhere; equal `Order` values tie-break by id. |
| Per-writing-system fields | Pass | Different writing systems both kept; same writing system picks one winner, the same on every replica. |
| Same GUID created on two devices at once | Pass | Fields from both merge into one object (`EnsureMergeableMap`). |
| Merge entry A into B while a sense is added to A | Pass | The late sense shows under B through the `MergedInto` read rule. |
| Part-of-speech cycle, parent-id fields | Pass | Cycle survives in the data; the read rule drops the parent of the lowest id in the cycle, the same on every replica. |
| Part-of-speech cycle, `LoroTree` | Pass | The engine ignores one of the two moves, the same one on every replica. |
| Long-offline device edits the same field | Pass, with a behaviour change | The offline edit loses even when it is later by wall clock, because Loro orders by logical clock. Harmony would keep the later one. |

The integrity rules (hide orphans, follow merges, break cycles) are about 30 lines of read-side code in `View.cs`.

## Version-vector relay

Stub server that stores opaque blobs keyed by (replica id, counter range) read from the blob header with `DecodeImportBlobMeta`; it never loads a document. Four clients, 30 rounds of random edits, each client offline a third of the time, with 20% of blobs lost, 20% duplicated and all reordered in both directions.

- 200 of 200 runs converged to a reference document. 23,618 blobs stored, 35,011 pushes refused as gaps and resent, 2,416 duplicates ignored, 47,424 imports left pending and healed by a later pull. Worst catch-up after the faults: 7 sync rounds. Nothing was stranded.
- Copied replica id: the server flagged all 3 blobs from the copy (same counters, different bytes) and stored none. On a client, Loro refuses the second writer's ops with `UsedOpId` and leaves state unchanged. Without the server check, two devices that receive the original and the copy in different orders keep different states; the error is loud but the documents do not converge.
- The server check relies on the server refusing gaps, so every overlap is either an exact duplicate or a conflict. A late duplicate of a blob that was later resent inside a bigger blob would be flagged falsely; a real protocol needs to handle that.

## Phones

### Android tablet

Release build of a plain Android app (`loro-spike/Android`) on the SM-T580, using the LoroCs NuGet plus a `libloro.so` built from the loro-cs crate with the NDK (8.7 MiB, built first try in 2.5 minutes). The .NET 11 Android workload runs Release on CoreCLR with composite ReadyToRun and a JIT fallback, not Mono AOT. Callbacks worked: `hard 20` and `relay 20` passed with the same outcomes as on desktop. Nothing crashed or was killed, even at 1.17 GB, because the kernel compressed memory into swap (138 MB in one run).

Times are two runs; memory is resident set size in MiB (baseline before any work: about 110). Open is file read plus import, with the file probably still in the OS cache.

| Entries / edits | File | Open | After open | Rebuild | Two-device day import | After it | 500 edits from one device |
|---|---|---|---|---|---|---|---|
| 5,000 / 30,000, full | 17.1 MiB | 0.51 / 0.49 s | 194 | 8.1 / 8.1 s | 2.2 / 2.2 s | 257 | 0.15 s |
| 5,000 / 30,000, shallow | 9.1 MiB | 0.32 / 0.29 s | 166 | 8.0 / 8.2 s | refused | | 0.16 s |
| 20,000 / 120,000, full | 68.7 MiB | 2.03 / 1.97 s | 343 | 31.9 / 32.2 s | 9.3 / 9.3 s | 539 to 549 | 0.14 s |
| 20,000 / 120,000, shallow | 36.5 MiB | 1.15 / 1.00 s | 248 | 32.5 / 32.0 s | refused | | 0.14 s |
| 50,000 / 300,000, full | 171.5 MiB | 5.20 / 5.40 s | 642 to 667 | 85.8 / 85.5 s | 24.2 / 23.5 s | 943 to 1,121 (peak 1,167) | 0.11 to 0.14 s |
| 50,000 / 300,000, shallow | 91.2 MiB | 2.79 / 2.38 s | 429 | 86.1 / 87.5 s | refused | | 0.15 s |

- The tablet is 5 to 8 times slower than the desktop on open, rebuild and the two-device import.
- The shallow snapshot refuses `day.bin` because those edits are based on versions before the cut.
- Rebuild time is the same with or without history; it is bound by the 339k per-object reads and SQLite inserts.

### iOS

Nothing ran: there is no Mac, device or simulator on this machine. The Android result says nothing about iOS, because the crash is specific to Mono full AOT.

- The iOS callback crash (uniffi-bindgen-cs issue 175) was checked by inspecting the shipped `LoroCs.dll` only: it has 13 callback interfaces registered from the `_UniFFILib` static constructor and none of their 133 methods carries `MonoPInvokeCallback` or `UnmanagedCallersOnly`, which is the pattern the issue describes. LoroCs is generated with v0.11.1+v0.31.0; the issue was reported on v0.11.0+v0.31.0 and is still open. `LoroValueLike` is one of those interfaces, so every field write calls back into C#, not only subscriptions.
- A fix exists as an open PR ([uniffi-bindgen-cs#193](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/193), 2026-11-05, adds `MonoPInvokeCallback` to every callback). Generating the bindings from that branch looks like less than a day of work, but that is a guess until it runs on an iOS device.

## Not tested

- Anything on iOS, including the callback crash and its fix.
- A current mid-range phone, a 64-bit Android build, and a MAUI app (the test app is plain Android).
- Memory-mapped open and Loro's `MemoryBudget` API (neither is in LoroCs 1.19.1; loro-ffi may expose them).
- The same project in Harmony, for comparison.
- An incremental projector driven by events (only that the events arrive and name the objects).
- Author metadata, undo, history browsing without checkout, saving pending imports.
- Disk-cold open (the files were in the OS cache).
- Real text. All content is random syllables and random GUIDs.

## Reproduce

From `loro-spike/Desktop`:

```powershell
dotnet build -c Release
dotnet bin/Release/net11.0/LoroSpike.dll gen D:/tmp/loro-spike-data 50000 300000
dotnet bin/Release/net11.0/LoroSpike.dll open D:/tmp/loro-spike-data/full.loro
dotnet bin/Release/net11.0/LoroSpike.dll rebuild D:/tmp/loro-spike-data/full.loro each
dotnet bin/Release/net11.0/LoroSpike.dll import-day D:/tmp/loro-spike-data/full.loro D:/tmp/loro-spike-data/day.bin
dotnet bin/Release/net11.0/LoroSpike.dll checkout D:/tmp/loro-spike-data/full.loro D:/tmp/loro-spike-data/mid.frontiers
dotnet bin/Release/net11.0/LoroSpike.dll shallow2 D:/tmp/loro-spike-data/full.loro D:/tmp/loro-spike-data/day.bin D:/tmp/loro-spike-data/shallow2.loro
dotnet bin/Release/net11.0/LoroSpike.dll import-fresh D:/tmp/loro-spike-data/full.loro 500 0   # set REMOTE=two for two devices
dotnet bin/Release/net11.0/LoroSpike.dll hard 200
dotnet bin/Release/net11.0/LoroSpike.dll relay 200
```

Generation needs about 5 GB of RAM and 3 minutes. Set `LORO_SHAPE=flat` for the flat shape.

Android: build `libloro.so` from the `loro-cs` folder of github.com/sensslen/loro-cs (tag v1.19.1) with `cargo build --release --locked --target armv7-linux-androideabi`, using the NDK's `armv7a-linux-androideabi21-clang.cmd` as linker. Then, from `loro-spike/Android`:

```powershell
dotnet build -c Release -f net11.0-android -p:RuntimeIdentifier=android-arm -p:LoroNativeLib=<path to libloro.so>
adb install -r bin/Release/net11.0-android/android-arm/org.sil.lorospike-Signed.apk
adb shell am start -n org.sil.lorospike/lorospike.MainActivity --es args "'open 5k/full.loro'"
```

Data files go in `/sdcard/Android/data/org.sil.lorospike/files/`; output goes to logcat tag `LOROSPIKE`.
