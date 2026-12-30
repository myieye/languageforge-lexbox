# Notes: tryout 23 (started 03:23 UTC Dec 30)

Worktree /home/user/wt/tryout23, branch claude/lab-tryout-23 = everything + lab-tryout-22. Harness scratchpad t23 (ports 5750/5760, vite 5770). Tryout has new steps: replay, sub, nest, rev, tree.

## Findings

- OK: backend killed while typing (page stays, or all killed), merge/undo killed at 28 random moments (all or nothing), exchange killed 10x, Add words killed 6x (word typed < 0.3 s before can be gone), replay same.
- OK: switch projects while typing, both ways; search + rename out of the filter + next; gloss order with edits; letters; review round with offline edits.
- OK: subsenses: parent deleted offline while FW moves/renames; merge with subsenses + FW tree change + undo.
- SMALL 1: Merge page: "Same meaning as..." menu numbers meanings 1,2,3,4 while the page shows 1, 1.1, 1.1.1, 2.
- OK: custom field text + field renamed/deleted in FieldWorks, meaning index with edits, middle subsense deleted, deleted word restored with offline edits: all converge.
- LOOK 2: word deleted in Lite, FieldWorks adds a (sub)sense to it, sync, Restore: the new sense comes FIRST, before the main meaning.
- LOOK 3: restored word: links of the meaning index gone; check delete+restore without a sync between.
- LOOK 3: with a sync between delete and restore; already fixed by lane 2 (#233, lab-restore-reversal-on-everything). Without a sync between, the links came back.
- SMALL 1 fixed on the lab branch (needs merge page + subsenses, so only there). Test in merge-words.test.ts passes; not run without the fix.
- LOOK 2 confirmed: new sense gets order 1, same as the first. Fix (OrderPicker asks for deleted siblings) + test in work; goes to claude/restore-entry.
- Keyboard: focus goes to the page's start after deleting a meaning; once after Mark reviewed following Next word (not reproduced yet).
- OK: empty project (phone+desktop), FieldWorks project opened directly killed 8x while typing: file whole, all texts there, project switching. LOOK 2 test fails first (2 of 2).
- LOOK 2 FIXED: lab branch and claude/restore-entry (#143); RestoreEntrySyncTests 8/8 on both, new test 2/2 failed before. Not merged up to restore-in-history/-version/-screens/-custom-fields.
- OK: reviewed word merged + marked again offline + undo; New Word draft stays with its project; Add words then other project at once.
- Known limit, not new: note typed offline on a word that was merged away stays with that word.
- DECIDE: moving meaning 1 (with subsenses) to the place of "2: three" when that has a subsense: next Sync puts it UNDER "three" in FieldWorks, all its subsenses along; the list shows it as separate until then. Rule of #138, known on #308, but the user docs said it can't happen. Docs corrected on #308 and lab branch.
- OK: two soaks, 590 texts typed on two devices with syncs at any moment and 24 kills of the backends: nothing lost (one miss was a text still in the field when my script closed the browser).
- Scripts: backend/FwLite/Tryout/scripts/t23 on the lab branch (paths /scratch/t23).
- END.
