# The groundwork release as one piece

Rehearsal, never merged. Branch `claude/lab-groundwork-together` = #267 at 8adbb9d83 (contains #257, #244, #130 and Harmony PRs 4, 13, 14, 15, 16)
+ #180 at 18c84a530 (with #159 and #161) + #123 at ed1f779e9. Develop is a4187395b.

**Result: the set works as one piece. No fault was found that comes from the combination, and no product code had to change.**

## Conflicts
| Where | Solution |
| --- | --- |
| #180: `SyncHostedService.cs`, `MergeRoutes.cs`, `CrdtFwdataProjectSyncService.cs` | As in #267's description and `resolution-with-180.patch`: finish a merge that FieldWorks already has, then look for skipped changes, then media, then the merge. `ThrowIfNeeded` comes before `beforeSave()`, so a refused merge is never recorded. The route checks after its reservation |
| #180: `UnreadableChangeTests.cs` (no textual conflict) | The patch has an older copy of this file. Take #267's file, and only change the route's parameters and the end of `AChangeThatArrivesDuringTheMergeStopsIt`. Otherwise two of #267's newest assertions get lost |
| #123: `SyncTests.cs` | Both sides added tests at the same place, both stay |

`claude/everything` has #180, #123 and #257 but not #267, so it has no solution for the guard to compare with. Its other parts of these files agree.
Harmony's source is identical to Harmony PR 16's branch. #123 asks for Harmony PR 4, and #267 brings it.

**Migrations:** only #123 adds one (`20261223181313`), after all of develop's. #257 and #267 add none. EF's check for pending model changes passes.
#123's own repair (forgetting the model versions of damaged projects) does nothing extra here, because version 3 rebuilds every project anyway.

## Results
| Check | Result |
| --- | --- |
| Fork FwLite, Fork API, Harmony CI on the merge (runs 52113329323, 52113331882, 52113346838) | green |
| Random histories, two versions, 20 % unreadable (`ThrowawayRandomTests`, LINKS=0) | 0 of 1,840 wrong (840 here, 1,000 in CI). Seeds 50162 and 2106 were run first and pass. New ids are random, so a seed doesn't replay exactly; that's why the next row exists |
| The same with many merged entries (BIAS=1), where #123's fault is | with #123 0 of 450, without it 17 of 60. So #123 is the cause of the two leftovers as far as this can be shown; 2106 itself was not traced |
| The same with links to senses (LINKS=1) | fails as #267 describes, 45 of 600 in CI. Without #123 as often (18 of 300, with it 20 of 300). Looked into 17: each time a link to a sense whose creation was skipped. #123 adds no other cause |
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
1. Release Harmony first (PRs 4, 13, 14, 15, 16), then everything here in one release. #267 not without #180, #267 not without #123.
2. FwHeadless (with Lexbox) before the apps. For this release the other order loses nothing either, since it has no new kind of change. From the next one on it's a must.
3. Don't release a value, a change type, or a way to create senses that older apps can't read before this release has reached people.
4. The first sync of each project takes longer (migration and rebuild), and each app's first opening too.

## Rollback of FwHeadless
- **To the develop build and forward again: safe if no merge is pending** and no newer app wrote something that develop can't read. Each step rebuilds the project once.
- **Before a rollback, look for `pending_merge/state.json` in the project folders** and let those projects sync first. Develop ignores it and merges again from the old snapshot: what people changed in the same words since can be lost. That is upstream issue 2512, and develop alone does the same when it's killed after sending (`develop-alone.py`: 2 of 2). The 1 of 106 is this. `cross.py` made a FieldWorks edit there of a word that was never sent, which can't happen; with a merge that was sent it can. 25 more histories that also edited the same words after a fault (`rollback-any`) happened to lose nothing.
- Forward again, this build notices the outdated merge and moves it to `pending_merge_outdated_…`.
- **To a build from before the hash columns were dropped (December 1 or older): not possible** once this one has opened a project. That's develop's migration, by reading.
- **Once an app is out that writes something new, never go back to a build without #267.** It would merge and delete in FieldWorks what it can't see.

## Not tested
- The deployed service in Kubernetes with the real Lexbox and Postgres; real apps on phones, Mac or Windows
- A large project with all parts together: time and memory. #257 and #180 measured theirs alone; the fork needs the database's size again on disk
- #258 is only in the simulator branch, not in this set. A kill in the middle of a Send/Receive without it can undo what FieldWorks users sent, as on develop
- `cross.py` fakes Send/Receive and Lexbox; only the simulator has the real LfMergeBridge
- Pictures and other files

## Files
- `*.cs.txt`: copy `ThrowawayRandomTests` and `OtherBuildTests` to `LcmCrdt.Tests`, the other two to `Testing/FwHeadless/Services`, in both worktrees where two builds take part. The variables are described at the top of each.
- `random-ci.yaml.txt`: how branch `claude/lab-groundwork-random` ran them (`-180` against #180 alone); replaces `fork-api.yaml` there
- `second-reader/`: the notes and throwaway tests of #267's second reader, unchanged. Their random test is the origin of the one here.
