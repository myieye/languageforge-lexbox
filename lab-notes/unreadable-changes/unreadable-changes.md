# Changes that a version can't read (rank 2, upstream Harmony issue 173)

Harmony fork PR 16 (claude/keep-unreadable-changes, on PR 15). Lexbox PR 267 (same branch name, on #257). Worktrees /home/user/wt/h-unreadable and /home/user/wt/l-unreadable.

## Where it stands, and why
- It has to ship with #257, which holds Harmony 13, 14 and 15, so both branches stand on the tips of those. None of 11, 13, 14, 15, #244, #257 does it already. Harmony fork "pull request 5" doesn't exist (404).
- PR 11 changes the same loop in SnapshotWorker (names the change that fails on apply). Expect one small conflict; both are wanted.
- No model version, change type or migration.

## Proof of the condition "a newer model version wrote it"
- `ChangeEntity.AuthoredModelVersion` = the author's newest model version, for every change, listed or not (DataModel.ToChangeEntity).
- Released versions are append-only (ReleasedModelVersionsAreUnchanged, EnsureAppliedVersionsUnchanged), so higher number = newer app.
- Kept by apps, folder and server (tests; the server's in CrdtServerCommitTests). Lost would mean 0, which stops the sync: the safe side.
- It fails only if a value is added without a model version: then old apps stop, as today. FixedListsInChangesTests reminds of it.
- Two unreleased branches can give the same number two meanings. Then it stops too.

## Risks and answers
1. Bug or damage: refused on replay, and on sending (new, the upstream branch would have uploaded a damaged change and blocked everybody).
2. FwHeadless: PROVEN data loss when it skips (sense moved to a word of an unknown kind is deleted in FieldWorks). So it keeps refusing: UnknownChangeHandling.FallbackForUnknownType.
3. Later changes that build on it: replayed from the kept change on after the update.
4. The update: ReconcileModelVersions replays from the oldest change of a listed type with AuthoredModelVersion >= the version. It runs at every first opening after an update; if it fails, an app opens with the old state and tries again at the next start, FwHeadless stops.
5. Going back a version: full rebuild skips the value; forth again restores it (tested in Harmony).
6. Speed: 7 to 17 microseconds per unreadable change, nothing otherwise.

## Found on the way, NOT fixed
- **FwHeadless loses FieldWorks data today with unknown change TYPES** (Fallback, also on develop): replace the create change in the lexbox FwHeadless test by an unknown type and the sense is deleted in FieldWorks. Matters for every coming release with new change types. Safe: deploy FwHeadless before the apps, or set UnknownChangeHandling.Throw there. For Tim.
- Same for a change that a newer version wrote and that throws when applied: skipped on FwHeadless too (by reading).
- A property unknown to the old app inside a nested object is dropped when it stores the change (by reading); only top-level ones are kept. An old app can so pass on a stripped change over Wi-Fi or USB.

## What a reviewer should attack
- `catch (Exception)` in PeekThenConcreteChangeConverter: can a bug in this version be mistaken for a newer change? Only if the author was newer; then the update shows it, as the failed update.
- After an update that still can't read the change: the reconcile fails at every start and any replay over it stops. Is that better than skipping? Chosen because skipping would hide it.
- An edit written at the reader's own version of an entity whose creation was skipped throws (EditChange.NewEntity) and stops the sync. I found no way an app writes one: it doesn't have the entity.
- Homograph numbers that the old app gives while it doesn't see a word can be duplicates, like with offline edits.
- FixedListsInChangesTests only sees enums, not other content that converters refuse (writing system ids, media addresses, colours).
- The text in SyncService for UnreadableChangeException has no test.

## Devin
Harmony 16 at 93a61ac6b: two findings, rejected with reasons in the description. Lexbox 267 at 8c20197ef: one, not severe, left.

## Second round: FwHeadless and unknown types (closed)
- Rule: no merge while DataModel.FindSkippedChange() finds something. ServerNeedsUpdateException in the sync service (before the merge, before Save), the same check in SyncWorker before the media sync, and in the regenerate-snapshot route (409).
- Compared: refusing at the download (Throw) leaves out what an earlier run stored: the merge reads only the tables, so it would go ahead. It also stops exchanging commits with Lexbox. The check is needed anyway and is enough alone, so FallbackForUnknownType is gone again.
- FindSkippedChange replays from the first change that a newer version wrote or whose type is unknown, so it also sees changes that can't be applied. It throws if the snapshots are from another model version (found by a test that forgot the reconcile and lost the new word).
- Status UnableToSync, no new one: old apps throw on an unknown status.
- On people's computers: only an import into a new project. FwLiteProjectSync CLI and LcmDebugger go through the same service.
- Next sync after the update needs a person to press Sync, as always.

Attack: a merge that takes the snapshot (RegenerateProjectSnapshot in SyncWorker) after the check before Save; a Harmony sync that started before the merge could still store an unread change in between. The fork in #180 closes that. A model version that forgets to list a type: then FindSkippedChange finds nothing after the update although the change was never applied; only FixedListsInChangesTests stands in the way (new types can't be forgotten, listing registers them).
## Independent review: risk list (written from the product diffs, before reading tests, descriptions or these notes)
1. Unlisted type: v4 forgets to list a type that v3 skipped. After the update stored == current and authored <= current, so FindSkippedChange says "complete" while the snapshots still lack the change. Merge undoes it in FieldWorks.
2. Wrong version: a type this version doesn't know, authored with a version <= ours (build from a branch, before the version bump). Blocked while unknown. After the update that adds the type, listing it only invalidates from the new number, so it is never replayed, and the guard then says complete.
3. /sync-harmony (onlyHarmony) runs the media sync on an incomplete model without a check: it deletes pending file rows whose resource only looks gone, and deletes/creates resources.
4. A guard that never lets go: experimental build with a type that is never released, or a version number we never reach. No exit but an update.
5. A change of the current version that can't be read (experimental build that used the same number) stops all sync of up-to-date apps.
6. Second check: CRDT side already written when it stops; is the retry clean? In-memory fwdata must be thrown away.
7. Marker lost by apps from before October 2026 (no AuthoredModelVersion) through a sync folder; by the server's database.
8. Silent misapply (extra JSON members ignored, changed behaviour) isn't seen by the guard; must be healed after the update.
9. Failed reconcile on the server is swallowed; guard then throws InvalidOperationException, not a clear answer.
10. Cost: replay in memory of everything since the oldest newer change, twice per merge.
11. Regenerated snapshot at a commit while something is skipped.
12. Oldest histories: every $type in v1.sql/v2.sql, sena-3 and the legacy regression data must be registered.

### Result (December 27, Harmony 16 at 740803043, lexbox 267 at ef8bacd2e)
**Risks 1 and 2 were real.** After an update that didn't list a type (or listed one that a branch build had written under a lower number), the kept change was never applied and FindSkippedChange said "complete": the merge would have undone it in FieldWorks. A later edit of the missing word even stopped the sync. Random histories before the fix: 19 of 40 and 2 of 40 wrong; after it 0 of 120. Fix: Harmony stores the oldest skipped commit in local state (`harmony:oldestSkippedCommit`) and the next model version replays from there, listed or not. It has to be in the build that does the version 3 rebuild: what an earlier build skipped isn't recorded.
**Risk 3 was real:** /sync-harmony ran the media sync on an incomplete model. Now skipped.
**Risk 4 stands, by design:** a change that no released version ever knows blocks FieldWorks sync for good. No exit but a version that knows it. Only FwHeadless's log and the person who presses Sync learn of it. Rule added to backend/FwLite/AGENTS.md. All 69 registered types cover v1.sql, v2.sql, the legacy regression data and sena-3. From the full git history, the only type ever removed since November 2024 is SetComplexFormComponentChange (removed July 2026, "no commits in prod"); ten days in October 2024 had delete:CrdtComplexForm… types. Before the first deployment, count unknown $type values in CrdtCommits.
**Risk 5 stands:** same number, different content (two unreleased builds) stops everybody's sync, as on develop.
**Risk 6 is a real gap without #180:** when the check before Save stops a merge, FwHeadless's database already has FieldWorks' new words. What FieldWorks changes in them (or deletes) before the retry is undone. 2 of 28 random histories with an arrival during the merge; 8 more lost a readable edit that arrived during a merge, which develop does too. With #180 merged in: 0 of 89, with those 10 seeds among them. So #180 before or with 267.
**Risk 7:** the marker survives the server, folder and HTTP (random histories). Apps from before October 2026 don't know the field and would drop it when they pass a change on over a folder; it reads as 0 then, and an unreadable change stops the sync. By reading only.
**Risks 8, 9, 11:** by reading. 8 is healed by listing the type. 9 ends as "unknown error" with a clear message. 11: a download in the moment between the check and the fork isn't seen; #180's reservation closes it.
**Risk 10:** not measured again.

FieldWorks random test: 120 histories with real files, three versions, server behind/updated/rolled back: 110 right, 10 wrong, all with an arrival during a merge.

Planted bugs: 9 in Harmony (7 noticed, 2 not: unknown type that is the only candidate, a skip that isn't forgotten; both tested now). Server checks: worker check off = not noticed, because the service check does the same (intended); check before Save off = not noticed before, tested now; worker and before-merge off = not noticed before, tested now; all off = 6 fail; media check, snapshot route = noticed.

Merged #180 (18c84a530) for real: solution as described, plus route parameters in the test and another expectation in AChangeThatArrivesDuringTheMergeStopsIt. 46 tests of both sides green; the rest of FwHeadless.Services was cut off by a time limit without other failures. #200, #214, #258: git merge-tree shows exactly the files that the description names. The two Harmony copies are identical (diff -r).

CI: Fork Harmony and Fork FwLite green at dfb85f56a, Fork API at ef8bacd2e (only two test lines later). No red test.
Devin: Harmony 1 new finding (skips by a build without the record; answered above), lexbox 2 (both risk 6/11, need #180).

Files: unr-random/RandomVersionsTests.cs.txt (Harmony; env ROUNDS, SHIFT), unr-random/mkrand.py makes RandomFieldWorksTests from UnreadableChangeTests (argument: worktree; env FIRST, ROUNDS, STATS), unr-random/resolution-with-180.patch.
