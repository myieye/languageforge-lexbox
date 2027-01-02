# The groundwork release as one piece

Rehearsal, never merged. Branch `claude/lab-groundwork-together` = #267 at 8adbb9d83 (contains #257, #244, #130 and Harmony PRs 4, 13, 14, 15, 16)
+ #180 at 18c84a530 (with #159 and #161) + #123 at ed1f779e9
+ #269 at fd68cbde0 (links to senses that an app can't read; since December 27, after the results below unless they say so). Develop is a4187395b.
+ #271 at 6e4c8b4da (the sync status doesn't wait for a rebuild; since December 27, after the results below unless they say so).

**State of January 1, 2027:** the release is on `claude/lab-groundwork-together`. Its page is [../groundwork.md](../groundwork.md), and [contents.md](contents.md) lists what it holds. Everything below is older, and where it differs on the order of releases or of Harmony's pull requests, the page counts.

**Result: the set works as one piece. No fault was found that comes from the combination, and no product code had to change.**

## January 1, 2027: a server that already has projects is updated, goes back, and is updated again
In a throwaway kind cluster inside GitHub Actions: Lexbox, FwHeadless, Mercurial and Postgres, all real, on one database and one volume. First develop (a4187395b), then this release, then develop, then this release again. Four copies of Sena-3. One client stayed on develop all the time, one was updated to this release on its old folder. The workflow and the tests are on `claude/lab-release1-rehearsal`, which is never merged.

**Result: nothing was lost and nothing differed.** After each step 3,328 objects per project were compared one by one between FieldWorks' file, FwHeadless's database, a fresh download and both clients, and every text that had been written was looked for there and in the Mercurial repository.
- **At the update:** one project had edits from both sides that weren't synced yet. In another, develop's FwHeadless was killed after its merge and before it sent it; the page's `unfinished-send-receive` file brought both sides' edits back. Both clients had offline edits.
- **Old and new together:** the old client synced with the new server in both directions, and the updated client with the old server. Live updates work on the new server in about a second, also for the old client. On develop's server there are none (#160), so they stop after going back.
- **Killed while it migrated:** `locks.py` found the project. Develop's FwHeadless doesn't answer for it any more, because it opens the project before it looks at a request. Other projects went on syncing; the page said before that they would wait too. This release's first sync removed the lock.
- **A folder from the backup, made before the first update,** was put back under this release at the end. The next sync caught up, nothing was missing. But everything had been synced with FieldWorks before, so this doesn't show what happens to newer edits from FW Lite that FieldWorks doesn't have yet.
- **Not covered:** the web pages and hgweb stayed develop's, because the release doesn't change them. The cluster makes new login keys with every start of Lexbox, so the clients logged in again after each change, which the real server doesn't need.

## January 1, 2027, evening: with #436 at e4da661bc
Merged without a conflict. Two agents read #436, each with a list of risks of their own. With the real SyncWorker and a real Send/Receive, on a throwaway branch: the folder moved to another drive with and without its files, new files from FW Lite meanwhile, a colleague, and back again. Every one of these syncs fails without #436. What FieldWorks itself writes when somebody leaves the files where they are was not seen.

The rehearsal below ran again with it (53194947332, at 33cf63d43): updated, back to develop, updated again, all 62 checks passed and nothing differed. Its projects keep their files in the usual folder, so #436 itself is covered by the tests above, not by this run.

One test of the viewer, `entries-list.test.ts` "adding entry at end", was red in WebKit in this set, because it read the list before it was drawn. It waits now, as in #139.

## January 1, 2027: the faults read by a second person, and the page's scripts
- **Read on its own:** the 14 commits on top of 38505400b. Two things were wrong, both fixed with a test that failed first: saving a word in FW Lite that turns a component link around lost the link, and the Sync dialog said "-1 new FieldWorks Classic commits".
- **Eight planted mistakes, all caught now.** Three weren't at first and have a test since: a writing system that is deleted in FieldWorks isn't shown there again, the second round of links starts from the old ones, and a Send/Receive of an upgraded project isn't refused when Mercurial can't be reached.
- **A logged error on the way of a Send/Receive:** tried with the real LfMergeBridge and a hub over HTTP that takes the push or refuses it. Only the first counts as a success.
- **The empty file after a cut-off sync** works (`InterruptedSendReceiveTests`).
- **Scripts:** `backup.py` with Sena-3, a database that was being written, odd names, links, a broken database and a stream that was cut off. `unreadable.py` with Sena-3 whose custom field was removed from the list, and a file that ends halfway. `behind.py` with seven made-up projects. `checks.sql` on Postgres 16 with Lexbox's real tables and made-up rows. Python 3.12, as in the pod.
- **Harmony:** 13, 14, 15, 16, 2, 9 and 2b8541e merged in this order on 836c9ac give exactly `backend/harmony`.

## December 30, later: does #324 stop healthy projects when several load at once? With #164 at 149e53139
**No.** FieldWorks' library fails in two places when projects load at once, and #324 looks at neither: it fails a whole load (its list of class names breaks, `SetClassName`), or closing a project (the shared writing systems, "Unable to set writing system"). #324 only acts on a single record that can't be read. **#164 is needed for its own reason:** those failures already happen on develop.

**What can run at once on FwHeadless:** syncs with FieldWorks wait in one queue. Beside it run Lexbox's `sync-harmony` route (one per project, for repairs) and the creation of projects. The daily Harmony sync doesn't load FieldWorks projects.

`race/` has the program: the real FwHeadless services in one new process, six projects with shared and own writing systems, an empty shared folder as after a restart. Send/Receive, media and Lexbox are fakes. 41 words each. Failed of all:

| | develop | develop + #324 | the set without #164 | the set with #164 |
| --- | --- | --- | --- | --- |
| Six syncs with FieldWorks at once (`workers`, 5 processes; worse than the real server) | 16 of 30 | 14 of 30 | 16 of 30 | **0 of 30** |
| As on the server: 3 queued syncs, 3 `sync-harmony`, 3 new projects (`routes`, 3 processes) | 6 of 27 | 6 of 27 | 6 of 27 | **0 of 27** |
| Six new projects at once (`create`, 1 process) | 0 of 6 | 0 of 6 | 0 of 6 | 0 of 6 |
| Only loading and reading every record, six at once (`loads`) | 7 of 210 | 0 of 180 | 2 of 180 | **0 of 180** |
| Records that the library reported as unreadable, in all of these | 0 | 0 | 0 | 0 |

The differences between the first three columns are chance: the code that fails is the same. In `routes` only the `sync-harmony` calls failed. In `loads`, 6 of develop's 7 were one round in which the class names broke; the others are the writing systems.

- **Nobody lost a word:** after every failure the same process synced the project at the next attempt. Closing fails only after the file was written.
- **The conflict-free merge** of #164 changes `ProjectLoader.cs` only; #324 changes other files. The two can be merged in any order.
- **#324 blocks nothing for good** (`repair`, one process, no restart): refused three times, `sync-harmony` still works, another project syncs in between, and the next sync after the repair works. The same after a made-up lack of memory while reading, an error while loading, and a file that the library gives up on halfway. The 61 bridge tests that load projects now pass in one run; without #164 30 of 43 failed. The error belongs to the loaded project, and FwHeadless closes that after every sync. In the app it goes when the last window with the project closes.
- **A passing error gets the wrong advice:** lack of memory while reading a record is also reported as "has to be repaired in the project file".
- **Full disk** (`disk.sh`, develop's six projects, first sync here with 1 and 6 MB free): all 12 fail with SQLite's or the system's message, and all 12 sync completely once there is room, nothing lost.
- **Develop's six projects opened by this build at once,** each needing migration and rebuild: 4 processes, 24 syncs and 6 new projects, none failed, every word there on both sides.
- **By reading:** the deployment replaces FwHeadless instead of running two side by side, so two versions never share a project folder.
- **Three planted mistakes, all caught,** each by another test: the error kept for the whole process instead of one loaded project (11 tests of `UnreadableObjectTests`), and each of #164's two calls in `ProjectLoader` left out (`LcmStaticCachesTests`, `SharedWritingSystemStoreTests`).

## December 30: with #324 at 0894786f8
A sync now stops and names the record when liblcm could read a dictionary record only in part.

- **Conflicts:** `LcmUi.cs`, `FwDataMiniLcmApi.cs`, `CrdtFwdataProjectSyncService.cs` and `fwheadless-merge.md`. Both sides added something at the same place, and both stay. In the sync, `StopAutoSave` comes before `ReadWholeLexicon`.
- **With #180, no conflict:** the check runs after a merge that FieldWorks already has was finished, and before a new one is recorded. So a stopped sync leaves nothing pending. `UnreadableFwDataSimulationTests`, only on this branch and on `claude/lab-cf-loss`, tests it with FwHeadless killed at three points before. It belongs into whichever of #180 and #324 is merged second.
- **With #267, no conflict:** a project with both faults reports the one that is found first, and the other one once that is solved.
- **Tested here (Debug):** 216 tests of the sync worker, stopped syncs, merges in a fork, unreadable changes, deleted list items and the new case, all pass in one run; also #324's sync test with a real project file, and its tests of single records with those of loading and saving a project.

## December 29: with #119, #282, #299 and #267 at 9458a98b7
The page for the rollout is [../groundwork.md](../groundwork.md). Debug builds, a shared machine with 4 cores. No product code had to change.

| Check | Result |
| --- | --- |
| Search table after the rebuild (`builds.sh` with STALE=1: outdated, missing and doubled records planted before) | 7 databases of develop and 2 of the December 1 release, compared with a freshly built table after every opening and every 60 edits: no wrong record |
| The same with 21,034 words and 7,011 outdated records (`LargeProjectTests` with APP=1) | none left after the first opening, nor after a new writing system, an edit, a deleted part of speech and a sync |
| App, first opening of that project | 34 to 37 s, at most 463 MB; later 2.6 s. **The numbers for the app further down are without the search table,** because that test ran like FwHeadless, which has none |
| Delete a part of speech with 3,703 uses | 2.9 s, develop 28 s |
| Receive the 200 waiting changes | 3.9 s, develop 25 s |
| Import 20,000 words from a FieldWorks file into an app | 143 s, develop 199 s. The four times in #282 are for creating the words alone |
| FwHeadless, 2,400 MB allowed | first sync 57 s and 1,619 MB, later 34 s; develop 37 s and 1,537 MB |
| `kill -9` during the first opening | 20 kills in a small project, two of which left the migration lock, and 7 in a row in the large one with the real FwLiteWeb: always opened afterwards, with the right rows |
| Two processes at once (`two-processes.sh`) | 6 of 6 equal a replay of the history. With the large project the second app gets an error after 31 s, and then opens it |
| An item added and deleted between two syncs (`DeletedListItemTests`, real sync worker with kills at 8 points) | 10 of 10 pass, without #119 all 10 fail |
| The same on a project where develop fails every time (`order.sh`) | 5 of 5: the first sync here works, and FieldWorks and FW Lite are the same afterwards |
| Random kills and failures with such items (`cross.py`, mode items) | 0 of 7 wrong |
| Apps updated first, and server updated first (`order.sh`) | 2 of 2 each |
| FwHeadless back to develop and forward (`cross.py`, mode rollback) | 0 of 12 wrong. **Until now this test wrote a path in lower case, which develop can't replay, and didn't notice that develop's syncs failed.** Both are corrected, so these 12 count and the older 106 only show that nothing was lost |
| Back to the December 1 release (`builds.sh` with OLD at that tag) | it can't open the project: `no such column: c.Hash`. The next opening here works, 2 of 2 |
| Projects of six old releases (simulator branch) | as before: the data is right in all 42, 35 have the known additional log entries |

New conflicts: `SyncTests.cs` (#119, both `using` lines), and `FlexBridgeMetadataCacheTests.cs` (#267 with #180: it can be in one test collection only, so `ContainsCommitTests` moved to #267's collection too).

## Conflicts
| Where | Solution |
| --- | --- |
| #180: `SyncHostedService.cs`, `MergeRoutes.cs`, `CrdtFwdataProjectSyncService.cs` | As in #267's description and `resolution-with-180.patch`: finish a merge that FieldWorks already has, then look for skipped changes, then media, then the merge. `ThrowIfNeeded` comes before `beforeSave()`, so a refused merge is never recorded. The route checks after its reservation |
| #180: `UnreadableChangeTests.cs` (no textual conflict) | The patch has an older copy of this file. Take #267's file, and only change the route's parameters and the end of `AChangeThatArrivesDuringTheMergeStopsIt`. Otherwise two of #267's newest assertions get lost |
| #271: a comment in `MergeRoutes.SyncHarmonyProject` | #180's reservation, #271's comment |
| #271 with #267, no conflict but no build: `MergeRoutes` needs `using SIL.Harmony` again | Added |
| #123: `SyncTests.cs` | Both sides added tests at the same place, both stay |

`claude/everything` has #180, #123 and #257 but not #267, so it has no solution for the guard to compare with. Its other parts of these files agree.
Harmony's source is identical to Harmony PR 16's branch. #123 asks for Harmony PR 4, and #267 brings it.

**Migrations:** #123 adds one (`20261223181313`) and #269 one after it (`20261227142704`), both after all of develop's. #257 and #267 add none. EF's check for pending model changes passes.
#123's own repair (forgetting the model versions of damaged projects) does nothing extra here, because version 3 rebuilds every project anyway.

## Results
| Check | Result |
| --- | --- |
| Fork FwLite, Fork API, Harmony CI on the merge (runs 52113329323, 52113331882, 52113346838) | green |
| Random histories, two versions, 20 % unreadable (`ThrowawayRandomTests`, LINKS=0) | 0 of 1,840 wrong (840 here, 1,000 in CI). Seeds 50162 and 2106 were run first and pass. New ids are random, so a seed doesn't replay exactly; that's why the next row exists |
| The same with many merged entries (BIAS=1), where #123's fault is | with #123 0 of 450, without it 17 of 60. So #123 is the cause of the two leftovers as far as this can be shown; 2106 itself was not traced |
| The same with links to senses (LINKS=1) | fails as #267 describes, 45 of 600 in CI. Without #123 as often (18 of 300, with it 20 of 300). Looked into 17: each time a link to a sense whose creation was skipped. #123 adds no other cause. **With #269: 0 of 600** |
| Again with #269 | Fork FwLite and Fork API green (runs 52128939840, 52128942268). LINKS=0: 0 of 300. BIAS=1: 0 of 200. `builds.sh`: 6 databases, the same data and rows after each of the 4 changes of build, develop's included |
| FwHeadless with a link to a sense that it can't read (new test in `UnreadableChangeTests`, only on this branch; belongs into #267 once #269 is in) | refused with the message, twice, and a Harmony sync works; after the update sense and link are in FieldWorks, and nothing is left to do |
| With the second reader's tests for #269 and with #271 | Fork FwLite and Fork API green (runs 52137222054, 52137224316, at cf16c9577) |
| Random FieldWorks histories (`RandomFieldWorksTests`), three versions, server updated and rolled back | 0 of 360 wrong, 93 of them with changes that arrived during a merge; 451 merges refused |
| Two real builds on one database (`OtherBuildTests`, `builds.sh`): develop makes it, this build, develop, this build open and edit it | 21 databases, after each change of build the same data and rows; no broken key. 14 were damaged by #123's fault on develop, all repaired |
| `kill -9` during the first opening (`kill-first-opening.sh`) | 24 kills, from before the migration to after the rebuild, one left the migration lock: all opened afterwards with the right rows |
| Two real builds of FwHeadless on one project folder (`CrossBuildTests`, `cross.py`), each step its own process, failed sends, Lexbox down, `kill -9` | develop and this one: 1 of 106, see "Rollback". #180 alone and this one: 0 of 75. This one and its next version, with unreadable changes: 0 of 103 |
| Develop had already stored changes that it skips; then migration, rebuild and guard at one first sync (`skipped-at-update.py`) | 0 of 6 wrong |
| Real LfMergeBridge and Mercurial (`simulator-guard.patch`, on `claude/lab-groundwork-simulator`, which also has #258) | all 161 tests pass, 7 of them new: a merge killed at five points or not sent, then an unreadable change, refused twice with a restart each, then the update, also killed once more |
| Projects of six old releases (simulator branch, `Upgrade`) | the data is right in all 42. 35 report more logged errors than listed (9 instead of 5): #130 opens the database twice more before the migration, and releases before December log a missing column each time. Only noise in the log, once per project. Without #130's call the one I tried passes |

## What could go wrong only together
1. **FwHeadless is stopped or killed between the refused merge and the update:** safe. The guard runs before a merge is recorded, the fork is dropped, FwData isn't written.
2. **An unfinished merge from before the rollout:** develop's server never has one, so at the first rollout this can't happen. It can if #180 is deployed alone first, or at later releases. It's finished or dropped first, then the guard stops the next merge. Its fork is migrated and rebuilt when it's opened. Safe.
3. **Rebuild at the first sync of a project with skipped changes:** safe; it is rebuilt, then refused, and complete after the update. Real only if somebody used a newer app or a branch build: no released app writes such changes yet.
4. **An unreadable change arrives during a merge:** the fork doesn't get it, the merge ends normally and the next one is refused. So the second check, before saving, never fires with #180; it stays as a guard.
5. **`regenerate-snapshot` with a pending merge and a skipped change** answers 409 until the update, also with `discardPendingMerge`. Intended, by reading.
6. **NO ACTION keys and rows that a skipped change hides:** no new failure, see the row about links.
7. **An older build on the new keys:** develop deletes, moves and rebuilds without a broken key, because Harmony removes references itself.

## Release order
1. Release Harmony first (PRs 4, 13, 14, 15, 16), then everything here in one release. #267 not without #180, #267 not without #123. **#269 not without #267:** without the key, only #267's check keeps FwHeadless from starting a merge with a link that has no sense.
2. FwHeadless (with Lexbox) before the apps. For this release the other order loses nothing either, since it has no new kind of change. From the next one on it's a must.
3. Don't release a value, a change type, or a way to create senses that older apps can't read before this release has reached people. With #269 in it, new ways to create senses are as safe as other new changes. Without it, an app stops syncing at the first link to such a sense.
4. The first sync of each project takes longer (migration and rebuild), and each app's first opening too.

## Rollback of FwHeadless
- **To the develop build and forward again: safe if no merge is pending** and no newer app wrote something that develop can't read. Each step rebuilds the project once.
- **Before a rollback, look for `pending_merge/state.json` in the project folders** and let those projects sync first. Develop ignores it and merges again from the old snapshot: what people changed in the same words since can be lost. That is upstream issue 2512, and develop alone does the same when it's killed after sending (`develop-alone.py`: 2 of 2). The 1 of 106 is this. `cross.py` made a FieldWorks edit there of a word that was never sent, which can't happen; with a merge that was sent it can. 25 more histories that also edited the same words after a fault (`rollback-any`) happened to lose nothing.
- Forward again, this build notices the outdated merge and moves it to `pending_merge_outdated_…`.
- **To a build from before the hash columns were dropped (December 1 or older): not possible** once this one has opened a project: FwHeadless can't open it, and the app shows the words but can't save. That's develop's migration.
- **Once an app is out that writes something new, never go back to a build without #267.** It would merge and delete in FieldWorks what it can't see.

## A large project
27,042 words, 37,020 senses, 43,012 examples, 2,550 links, 41,426 commits with 170,929 changes; database 281 MB, FieldWorks file 80 MB. Made by develop, from a FieldWorks import and 40,000 edits by eight people. Then 200 edits in FW Lite and 50 in FieldWorks were waiting. 4 cores, nothing else running. FwHeadless ran as in its container: server GC, 2,400 MB at most. Send/Receive is a fake and Lexbox a small local server, so network and Mercurial come on top.

| What | Time | Peak memory | Extra disk while it runs |
| --- | --- | --- | --- |
| App, opening with develop | 3 s | 310 MB | 0 |
| **App, first opening** (migrations, rebuild) | **47 and 52 s** | 446 MB | 266 MB |
| App, later openings | 3 s | 310 MB | 0 |
| FwHeadless, a sync with FieldWorks, develop | 56 and 59 s | 1,714 MB | 104 MB |
| **FwHeadless, the first one** | **89 and 108 s** | 1,746 MB | 605 MB |
| FwHeadless, later ones (with #180's copy) | 50 and 51 s | 1,883 MB | 419 MB |
| FwHeadless, first Harmony sync alone (the daily one) | 45 s | 548 MB | 266 MB |
| **Two such projects at once,** both for the first time: one with FieldWorks, one with Harmony only | 94 s | 1,742 MB | 796 MB |
| The same, the second starting when the first begins to merge | 95 s | 1,951 MB | 796 MB |
| The same with only 1,600 MB allowed | 108 s | 1,529 MB | 796 MB |

- **The memory is enough.** Most of it is FieldWorks' data and the project snapshot, and develop needs the same. .NET takes what it may have, so with less it's only slower. Two merges never run at the same time, because they wait in one queue.
- **Many rebuilds at once, no limit needed** (`multi.sh`, #257 alone, the same project several times, 2,400 MB). Six rebuilds: 95 s and 1,118 MB (three: 56 s and 784 MB). A merge and three rebuilds from the start: 95 s and 1,820 MB; with the three starting in the middle of the merge: 102 s and 2,121 MB. Nothing was killed or failed. One after another, six would take four minutes.
- **The data is right:** after the first opening every projected table and all changes are the same as before, no broken key. The first sync brings over the same number of changes as develop's.
- **What people see:** the app says once "Still opening the project... can take a few minutes" for about 50 seconds. The first sync with FieldWorks takes about 40 seconds longer.
- **The wait in the Sync dialog is gone with #271.** Before, FwHeadless rebuilt a project before it answered any request about it, even the dialog's question for the state and the trigger. Now the state is read without opening the project, and a sync opens it when it's its turn in the queue. The app asks for the result for up to 15 minutes.
- **Timeouts on the way:** the app gives up on one request after 100 seconds, Lexbox after 5 minutes. The ingress has no setting in the repository, and ingress-nginx's default is 60 seconds. The app's comment about 30 seconds is from the pull request that made the dialog (May 2025); nothing in the code or the deployment files sets such a limit for these requests.
- **When projects are opened on FwHeadless:** a merge (one at a time), a Harmony sync 5 seconds after somebody's edits reach Lexbox and once a day (spread over 24 hours), and the lexicon API. So nobody has to rebuild all projects when it starts.
- Disk: the first sync needs about twice the database's size for a moment. Production's volume has 50 GB.

## Not tested
- A real lack of memory (only made up), and a disk that fills up during a Send/Receive
- The deployed service in Kubernetes with the real Lexbox and Postgres; real apps on phones, Mac or Windows
- A large project on a phone, on a slow server, or with the real Send/Receive
- #258 isn't in `claude/lab-groundwork-together`, only in `claude/lab-groundwork-more` and the simulator branch. A kill in the middle of a Send/Receive without it can undo what FieldWorks users sent, as on develop
- `cross.py` fakes Send/Receive and Lexbox; only the simulator has the real LfMergeBridge
- Pictures and other files

## Files
- `backup.py`, `unreadable.py`, `behind.py`, `checks.sql`, `locks.py`: for the day of the release, see the page
- `*.cs.txt`: copy `ThrowawayRandomTests` and `OtherBuildTests` to `LcmCrdt.Tests`, the other two to `Testing/FwHeadless/Services`, in both worktrees where two builds take part. The variables are described at the top of each.
- `LargeProjectTests.cs.txt` (copy to `Testing/FwHeadless/Services` in both worktrees), `large.sh`, `large-measure.sh`, `lexbox.py`: the large project
- `multi.sh`: several large projects at once, each needing a rebuild
- `race/`: several projects at once in the real FwHeadless. Copy the two `.txt` files as `backend/Race/Race.csproj` and `Program.cs` into each worktree, build, then `prep.sh` and `run.sh`
- `random-ci.yaml.txt`: how branch `claude/lab-groundwork-random` ran them (`-180` against #180 alone); replaces `fork-api.yaml` there
- `second-reader/`: the notes and throwaway tests of #267's second reader, unchanged. Their random test is the origin of the one here.
