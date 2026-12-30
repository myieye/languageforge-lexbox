# markreview (independent review of #304)
Start 15:23 UTC, worktree /home/user/wt/markreview, head 103530dc5.
## Own list from the diff (before reading tests/notes)
1 MarkReviewed with Seen null from JS = silent unmark (Seen null means taken away)
2 content of a word that changes without a change on its parts: component entry deleted, part of speech/domain/type/publication deleted
3 proper-subset rule ignores a mark when old mark lists a commit this device lacks -> can't clear (only with not-readable)
4 GetEntryReviews gives newer Seen than the entries a list shows
5 duplicates in MarkReviewed throw; 6 NULL in SQL NOT(...) -> not counted; 7 compaction of deleted snapshots
8 cache by max(rowid), 9 count of "changes to sync" with marks, 10 permission
Plan: random 2-3 device test with content oracle: Reviewed => entry equals what the marker saw
- 15:50 RandomHistoryTests written; CI vitest failure = diff-entity-coverage lacks ReviewMark (real, fix)
## PAUSED ~15:43 UTC. All work is on claude/lab-reviewed-mark-review (work in progress, last edits NOT built); nothing pushed to claude/reviewed-mark
Found:
- A (proved, fix in ReviewQueries, red-first test AComponentThatIsDeletedItself): a complex form stays "reviewed" when its component word/sense is deleted. Green with the fix in the run of 240 (Reviews + 200 seeds).
- B (OPEN, seed 1036, only extra look): devices with the same commits disagree until a replay. Probably a stale intermediate deleted snapshot of a sense that was deleted, then moved by a later commit (not proved). Fix idea: one CTE Deleted(EntityId, EntryId, SenseId, ComplexFormEntryId, ComponentEntryId, ComponentSenseId) from Snapshots that are deleted AND have no later snapshot (by Commits DateTime, Counter, Id); it replaces the NOT IN <table> checks. Check the index on Snapshots.EntityId and the query plan test. Then make a small red-first test of it.
- C (test MarkingWithoutWhatWasSeen_IsRefused written, not run, GUARD NOT WRITTEN): JS call without seen => null list => stored as unmark. Add an ArgumentException in CrdtReviewApi.MarkReviewed.
- D CI 52551525087, "Viewer unit tests" failed for real: diff-entity-coverage.test.ts lacks ReviewMark. Opt-out added, vitest not run. The other two jobs were still running when last read.
- Sync notification test TheScreenIsTold_WhenAMarkComesOrGoesBySync written, not run. TwoDevices/RandomHistory now sync over JSON, not run.
- Judged fine by reading: AuthoredModelVersion approach for unknown types (stale again after the app is updated), own-commit rule, writes go through AssertWritable, plugins have no way to mark, cache key.
- Known, rare, not fixed: link refused as a circle comes alive when the other link is deleted late; no screen event for a change of an unknown type; activity detail shows a mark as raw JSON; GetEntryReviews after GetEntries gives a newer Seen than the list shown.
Next: fix B, C; RandomHistoryTests seeds: put Range(1000,200) back to a few (keep 158 and 1036); run Reviews (/tmp/run/keep/mr.sh <filter>, log mr-t.log) and vitest; plant 6+ bugs; speed at 20,000 words with the new join; real app; read rest of CI; push to claude/reviewed-mark; review record of #304; Devin once.
- 20:55 UTC: B and C fixed (B = stale snapshot of a deleted sense, not the subset rule), 300 seeds green, speed measured (one word 12 ms, list 0.6 s), planting via /tmp/run/mr/plant.py -> plant.txt. Then real app.
- 21:20 UTC pushed to claude/reviewed-mark as 729ba548b516a8677468eac8e7f1f9396af549af; waiting CI + Devin, then update the PR body
- 21:35 pushed e384fbb697a7e340d6af541fa51bb56062288dd5, CI dispatched, body updated. Only CI result left.
- DONE 22:25 UTC: claude/reviewed-mark 28356be51, CI 52619391562 green, body updated, Devin ran on 729ba548b.
- Subset rule: deterministic, not the cause of fault B, keep it. No change to the stored JSON.
- Scripts: /tmp/run/mr/plant.py (planted bugs), SpeedTmp.cs, app/marks.mjs (real app).
