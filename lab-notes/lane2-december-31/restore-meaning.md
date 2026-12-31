# restore-meaning: bring back a deleted meaning or example

Searched the tracker, #143 #144 #231 #302 #380 and all branches: nobody built or rejected it. #302 lists it as a known limit ("A meaning or example that was deleted from a word that still exists can't be restored here").
Branches: claude/restore-meaning (on #380 claude/history-of-meanings), claude/lab-restore-meaning-on-batch30. Worktrees /root/wt/restore-meaning, /root/wt/restore-meaning-lab.

## Design

- Backend: EntryRestoreService.RestorePart(id) and GetDeletedParts(entryId). Same undelete patch as for a word, same metadata key RestoredEntry, holding the id of the meaning/example. No new change type, no stored member.
- A move to its own word follows in the same commit, because the patch alone would leave a living meaning under a word whose delete arrives later.
- RestoreLateParts works for a restored meaning too.
- Word deleted as well: the word comes back first (word restore), then the meaning. Word merged: comes back in the word that holds it now.
- Screen: Restore on "Delete sense/example" in Activity; in the word's History the link to the meanings says how many are deleted, the list ends with the deleted ones, and the history of a deleted one has Restore.

## Risks (written before the code)

1 undelete under a deleted word (delete arrives later, or was unknown) -> breaks every FieldWorks sync
2 examples deleted before the meaning come back; examples deleted with it don't
3 example/link added, moved in by somebody offline while it was deleted is lost (late parts)
4 link to the meaning: lost for good when the other word was deleted and restored in any order
5 the first delete isn't the own one: word deleted first, then the meaning's own delete arrives -> state "before" is empty
6 domains, part of speech deleted meanwhile: dangling reference; must be named
7 restored on two devices; twice at once; not deleted any more; came back otherwise
8 moved to another word before / while deleted; that word deleted / merged / undone merge
9 combined (merged) meaning offered as deleted: would double it
10 FieldWorks: place, pictures, examples, translations; second sync writes nothing; deleted in FieldWorks and restored in Lite
11 subsense: comes back under its parent or at top when the parent is gone; its former subsenses
12 custom fields, reversal entries, variants, comments, reviewed mark (combined app only)
13 snapshots regenerated differ; other arrival order; old app versions
14 roles; FieldWorks project shows no button; the history call is slow in a large project
15 Activity / History call it "Restored word"

## State

- Merged #143's new head up through #144, #302, #380 (pushed), so the FieldWorks sync's own late-part step is below this branch.
- LcmCrdt random histories (3 words, 24 steps, 2-3 devices, control = same history without deletes/restores), seeds 10-49: 0 lack anything, 33 of 40 are also the same in every place, all devices equal, regenerated snapshots equal, nothing alive under a deleted parent.
- Found on the way: a link to a meaning was lost for good when meaning and other word were both deleted and the meaning was restored first (also through #143's word restore). Fixed in GetLostLinks (the linked meaning counts as the other end).
- Found by the UI test: the Activity header showed either Edit or Restore; a deleted meaning's word still lives, so both show now.
- FieldWorks random histories (real project files): 40 on the branch and 40 in the combined app, 0 lack anything, 32 and 32 the same in every place. Seed 13 first "lacked" an edit made in FieldWorks and deleted there before its sync: never reached Lexbox, so the test syncs before a FieldWorks delete; listed as a limit.
- Combined app: RestorePart follows merges of word/meaning; combined meanings are never offered; deleted parts of a merged word are listed in the remaining word. RestorePartMergeTests (19), reversal links use RestorePart now.
- 8 planted bugs: all noticed. Two were not at first, because my rewrite of HasWhatOthersDidMeanwhile had dropped #143's new order "ArrivesLaterFromAnOldApp"; it is back, for words and meanings.
- Real app (combined, example project, no sync): meaning deleted, restored from History (editor refreshes), history rows "Restored/Deleted/Added meaning", Activity; meaning and then its word deleted, both back from Activity.
- Hot spots for the reviewer: PartsHistory.Load (finds the first delete when the own one isn't it), GetLostLinks (`otherIds`), the move in the same commit, RestoreLateParts for senses. Order of a restored example in a combined meaning is its old one, so it can stand before the other's.
- Not done: ux-expert (place was obvious from the brief), old releases, Lexbox itself, WebKit, speed of GetDeletedParts in a large project.

## Handover

PR #406 (draft) claude/restore-meaning 2f68d3cea on claude/history-of-meanings (#380). Lab claude/lab-restore-meaning-on-batch30 359b33f69.
CI: branch Fork FwLite 52894539173, Fork UI 52894544603; lab Fork FwLite 52894541696, Fork UI 52894548678.
Pushed merges only: #144, #302, #380 got #143's new head db9f50fca.
Many seeds: RESTORE_SEEDS=10-49 with the tests ManySeeds in RandomPartRestoreTests and RestorePartSyncTests.
