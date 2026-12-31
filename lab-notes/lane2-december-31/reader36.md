# reader36: my own risks for #407 (made from the code alone, before notes/tests)
1. SyncDate > merge.DateTime as "came later than the merge": wrong when the commit was already here undated (Wi-Fi first, Lexbox after the merge), then merge sent to somebody nearby. Left-out text comes back?
2. Own undated edit is treated as "sent" although the author of the merge had it by Wi-Fi: C writes X, Wi-Fi to A, A merges leaving X out, A->Lexbox, C->Lexbox. Left-out text comes back?
3. Clock ahead at a sync, put right before the merge: SyncDate later than merge.
4. Second SyncWith fails: status Success, dates set, UploadProject rolls back.
5. Undo of merge that somebody else made at the same time as the step; undo then redo.
6. Chain a->b->c, edit in a, merge b->c by another device.
7. Deletion of remaining word at the same time (write brings it back?), deletion of merged.
8. Emptied text on either word; does the step write the old one back?
9. Two devices write at once: same text, different order; does it settle?
10. Repeated syncs, host role on Wi-Fi (only the initiator runs the step).
11. Old app peers. 12. Restored file. 13. Large history cost each sync.
## 22:00 found (tests in r407 LateWorkOnMergedTests P1..)
- P1 REAL: Ann types, nearby to Ben, merges leaving it out, Lexbox, nearby Ben again -> "chosen; LATE". Cause: SyncDate > merge.DateTime clause; redundant since receivedBefore. Plan: remove. Same cures wrong clock (P3).
- P2 REAL, ordinary with Wi-Fi: Ben types, nearby to Ann, she merges leaving it out and uploads first; Ben syncs -> text back. Cause: own undated = sent. Plan: undated-not-sent only when later than the merge.
- P9 to test: same for KeepBesideMerged (own text of the remaining word that she replaced).
- P5 known limit: undo at the same time as the step: text in both words, stays visible.
- OK: chains, emptied, merged again, two words merged into one, two devices.
## 22:05
- Fix in r407 (LateEditsOfMerged.cs, copy /tmp/run/reader36/fixed.cs), not yet committed. New LeftOutOfAMergeTests: random orders of nearby + Lexbox syncs. Old code: 39 of 80 orders bring a left-out text back. Fixed: 0 of 80, everything unseen arrives, no second write.
- next: the same with syncs interrupted before the step; small histories sample; plants; undo each older fix; commit; #190/#144/#298; PR texts
## 22:25
- Pushed 5f58bc2c7 on claude/late-edits-of-merged. CI run 53046999455 (Fork FwLite). plant.py -> /tmp/run/reader36/plant.out; small histories (28 min cap) -> table.md, from a copy of the build.
- Interrupted syncs (half of them) : 1 of 60 orders leaves an unseen text hidden (typed before the merge, sync cut). Known limit.
- Recommendation: record in the merge what its author had seen (sync state in the commit metadata) before the switch; then sent/undated/arrival guessing can go.
## 22:32
- small histories "killed before the write": 436, kept 158 -> 145 (typed before the merge + app killed), gone 0. That's the price of the fix.
- #298 fef993572: 29 tests pass in Chromium, both places planted -> its test fails. #144 ed916a9f4: 19 pass in Chromium. #190: 281 filter tests pass; plants running (t190.out)
- lab: git cherry-pick 5f58bc2c7 applies cleanly to 677997eb8/87def3f4e; two UpdateSyncDate calls in tests need the ids. worktree r36-lab, running (lab.out). Remove worktrees r36-* at the end.
- plant "own is null ||" : nothing notices, equivalent (own.Length == 0 returns anyway)
## FINAL 23:10
- #407 5f58bc2c7, CI 53046999455 green. Lab form: claude/lab-reader36-lane2 c657c2dc2 (one commit on 677997eb8, applies to 46aa4e08c of the other helper), 85 tests pass. In the lab the SyncDate check stays, because CrdtHttpSyncService dates on arrival (test AnEditThatArrivedBeforeTheMergeCouldBeSent), but own merge + arrival order.
- 7 plants all noticed; earlier fixes undone: 06a29aefe (speed) has no test. #190: 2 plants noticed. PR texts of 407/190/144/298 updated. Worktrees r36-* removed.
- Advice: keep writing, but record in the merge what its author had seen before the switch.
