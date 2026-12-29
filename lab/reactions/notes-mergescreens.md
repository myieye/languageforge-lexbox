# notes-mergescreens
Worktree /home/user/wt/mergescreens, branch claude/merge-dynamic-screens (on claude/homograph-dynamic aa50ebe2f + variants screens + #277/#133 + #139). One branch, one commit each for #268, #273, #280.
Scripts: ms-pw.sh (playwright, port 5391), ms-cs.sh. local.config.ts in tests/ui is ignored, never commit.
- 00:10 local: three commits done and tested. Working on: Activity/history of the new merges (MergeOutcomes.cs), release list comment, docs, real app, PR.
- 02:00 local: PR 298 (draft). Head 5a1033f61: Activity/history done, real app tried (scripts /tmp/run/ms-app/one.mjs, two.mjs; two devices over a sync folder). CI started by hand; Devin next; PR text /tmp/run/ms-body.md.
- 02:35 local: pushed final 217295c1a, CI running, then publish with ms-pub.py '<CI sentence>'
## END STATE
- PR 298 (draft), claude/merge-dynamic-screens 217295c1a, base claude/merge-dynamic-screens-base 2eeadf542 (only homograph-dynamic 019ea3818 + variants-dynamic-screens + edit-keeps-its-start (#277, #133) + steady-webkit-list-tests). All CI green. The UI job takes 44 of its 50 minutes.
- When homograph-dynamic moves: merge it into the base branch first, then that into this one.
## For #149 (claude/everything 3f596ea25)
- Plain merge: 126 conflicting files. Reason: #149 has the old line's commits, this branch has the same screens without their history.
- Take the data line first (its own notes). Then for the viewer solve per file with `git merge-file ours base theirs`, base = claude/merge-6-likely-duplicates 995df80f8 (its content is in #149): src/lib/merge/** then merges without a conflict. With `git merge-tree --merge-base=995df80f8` 116 files stay, mostly the data line and #277/#133/#177 parts that #149 has in newer form: take #149's there.
- Take #149's version of: EntryView.svelte (plus one line: sendUnsent returns while bringingBack.has(entryId)), EditEntryDialog, entry-autosave, autosave, merge-edit, notifications, NewEntryDialog, EntryOrSensePicker, merge-undo.svelte.ts.
- Take this branch's version of: merge-change.ts and its test, ChangeOutcome.svelte, MergeOutcomes.cs, HistoryService.LoadChangeContext/GetHistory/GetEntriesMergedWith, SyncResultsProcessor's part for merges.
- Drop in #149: the fact kind mergeEntries and the cases for TakeMerged:/Repoint:/UndoSenseMergeChange/GiveBackMergedChange in change-summary.ts (here: kind merge with undo), the merge test in activity.test.ts (here: merge-activity.test.ts), change groups/names for the old types (#198), `MergedInCommitId`.
- GetHistory in #149 returns an array with info: the IntoId condition and HadNoEffect have to go in there too. #144's Restore: ActivityItemChangePreview passes isMerged there, merged here; badge 'restored' has the same name.
- Custom fields (#202): MergeEntries takes customTextsChosen there; their texts must go into Edits.
