# Review of #406 (restore a meaning/example), second agent

## Risk list, written from the diff before reading the author's notes, description or tests

1. Old app: undelete = json patch on DeletedAt + EntryId; then Move*Change. Does every released app know the moves? Unknown change -> OpaqueChange -> differs only if a delete of the parent arrives later.
2. RestoredEntry holds a sense id: older #143 code filters by Entries -> harmless? server doesn't read it? Activity label on older apps ("Restore entry").
3. Two devices restore; second deletion; delete concurrent with restore.
4. Word deleted/merged/meanings merged in between: what does RestorePart do with a merged sense in the lab (Merged != null)?
5. FieldWorks: delete there, edit at the same moment, interrupted sync; place of the meaning = old Order, ties with a meaning that took the place.
6. Order ties: same Order as another meaning -> sorted by id, FieldWorks sorts otherwise?
7. Subsenses in the lab: restoring a parent; a subsense whose parent is deleted; restoring a subsense alone.
8. History hides ALL moves of a restore commit, also real ones (MovedTo).
9. Undo/restore-version of the restore row itself (#302 on a restore commit).
10. Observer/no write access: buttons; readonly RestoreLateParts; backend guard.
11. Speed: GetDeletedParts at every open of the history dialog; PartsHistory.Load scans; hundreds of changes; large project.
12. Late parts for a restored sense (example/link added elsewhere to the deleted meaning) - restoredIds now has sense ids.
13. PartsHistory.Load's change (while loop over earlier deletion) also changes RestoreEntry (#143) behaviour.
14. FindDeletion by DateTime equality: two commits with the same time.
15. Missing pos/domain/custom field: reported or silently gone. Pictures/audio without file.
16. Comments, reviewed marks on a deleted meaning.
17. UI: name of deleted part, double click, dialog closing during restore, navigate from Activity losing the place, FwData projects (no history service).

## State (04:55)

- Worktrees made by /root/wt/setup-review406.sh; old app = develop in /root/wt/olddev406 (OldApp). Helpers r406*.sh in /root/wt.
- Merges #144,#302,#380: purely automatic (remerge-diff empty). Lab merge 3d0f43ac2: only conflict markers.
- UX (ux-expert): in-place message; built the cheap one = the word's existing "was deleted / Restore" message for meanings and examples (e467f45c3, 992aa64fc on #406; merged in lab with autosave variant).
- Own random test RandomRestoreWithOldAppTests (lab, real old app via OLD_APP): seeds 1-44: 0 failures; seed 7 example ends in another meaning; 2,12,44 order.
- 05:25: found: a restored last meaning/example tied in Order with one added since; id decided (10 of the 12 differing runs in the author's test). Fixed cd39e2971 (OldPlace).
- #406 added to GitHub stack 145 (with #302 and #380, which weren't in it either). That started 4 CI runs on #302/#380: cancelled.
- Somebody pushed ad2cf7b9c into #143 meanwhile: merged into #406 (2bb6ba789) and lab (f658b1b21), its conflicts solved as in claude/lab-shipped-setting.
- Planted bugs: /root/wt/r406plants.sh, output /tmp/claude-0/r406-plants.out (PLANT env; plants live uncommitted in review406-lab EntryRestoreService.cs - git checkout it before committing)

## Final (07:35 local)

- #406 at 349eb33e8 (CI by itself since it is in the stack: Fork FwLite 52909731956, Fork UI 52909731944). Lab claude/lab-review-restore-meaning 7b65b6184 = lab-batch31 901072ea1 + #406 + rule for merged words + RandomRestoreWithOldAppTests. No CI started on it.
- TRAP: #143's c62bd8bdb merged as is into #406 loses late links to a restored meaning (4 tests). Fixed in 349eb33e8 (ends include ComponentSenseId). Batch 31's variant version already counts it.
- 349eb33e8 also contains the timing fix of #380's test "slow history" (meant as own commit, slipped into the merge); batch 31 has the same fix as answerNow.
- Own random test: seeds 1-74, old app = develop build: OLD_APP=/root/wt/olddev406/backend/FwLite/OldApp/bin/Debug/net11.0/OldApp.dll RESTORE_SEEDS=1-74. 0 failures. 3 with an example in its former meaning (moved concurrently with a delete of the word; seeds 7, 57, 61), 5 other order (2,12,44,68,71), all explained: chosen beside a deleted one, or restorer hadn't seen a move.
- Author's test in lab: 28 -> 32 of 40 the same in every place after the tie fix.
- Expectation changed in RestorePartMergeTests.AnExampleOfACombinedMeaning (ids decided it before).
- Not tested: WebKit, real Lexbox/Send-Receive, real FieldWorks, files of pictures/recordings missing on disk, screen reader, notice when the connection drops while deleting.
