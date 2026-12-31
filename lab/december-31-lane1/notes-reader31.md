# Reader of batch thirty-one
Started December 31, 06:21 UTC, on claude/lab-reader31 at 901072ea1.

## Own list, written before tests, descriptions and notes-batch31
1. Restore search: it is a filter before the repair, so whatever it leaves out is lost for good. Must hold: every restored entry that the repair would change is in the filter. Suspects: link to a sense (deleted itself, in a deleted entry, moved, merged), link whose end was merged away twice, two equal links of which one follows a merge, end deleted in the same commit or at the same time, variant links with the same ends as component links, link deleted long after it was added, second delete and restore.
2. Restore search: it must not grow again (each restored word searched in every sync): merged ends, variants, removed equal links.
3. Links to a restored meaning (the case of #406): the meaning itself must be an end.
4. Custom field: "arrived" may stay and hide later texts; own save may count as somebody else's; single field in another writing system; two inputs.
5. Caption: order of arguments of mergeEdit, picture gone between read and save, new picture sent twice.
6. Part of speech: renamed to the same, cleared by one side, deleted meanwhile, writing systems the form doesn't show.
7. Plugin: check sees its own fields as changed (headword, homograph number, order), new entries, comments and deletes without a check, batch of the same word.
8. Deleted project: failed delete that leaves the project, event before the delete worked, drafts written after the forgetting (late timers), a new project with the same code, FieldWorks projects with the same name.
9. Merges: lines lost from one side; the same fix put in twice in different forms; mocks that name conditions; settings combined with restoring.
10. Order of meanings while both sides move.

## Order of meanings (the two red pairs), traced and run
- All ten timings and the two with only FieldWorks run for the two pairs and two others: in FwLiteDuringTheSync and FwLiteWhileAMergeWaits the result is always both moves, [S2 S1 S1a S1b S0]. In every other timing one person's whole order wins, always the same person's.
- Why: in those two timings neither side has seen the other's move. The server turns the FieldWorks move into a new place for S2 only, FwLite's move is a new place for S0 only (one SetOrderChange each), so both apply, whatever comes first. The product is right, the expectation was too narrow.
- Corrected: for these two timings the judge now accepts exactly one order: any two items are the other way round exactly when somebody turned them round. The two orders that it accepted before are findings there now. The other timings are judged as before. When an item got another parent, the old rule stays.

## Restore search
- Random histories on the lab (3 devices, deletes, restores, moves, links, variants, merges, undone merges): the search is compared with a full look into every restored word.
- Seed 171: a link from a word to the word it was merged into; the full look adds it and it is dropped again. The search leaves it out rightly.
- #143 alone (c62bd8bdb), not the lab: a meaning isn't an end of its link. Three deletes and two restores that don't know of each other lose the link. The same cause as on #406.

## Deleted project in another window (combined only)
- The forgetting (d0eda27d2) had no test. It runs one tick after the deletion, and what was typed in a deleted word is stored one tick later than that, so it stays in session storage for the next project with this code.

## Lost lines of the merges
- Compared for every merge from 95b9c1057 to 901072ea1 (script r31-lost.py). Every line that is missing has a newer form; looked up in the code, nothing lost.

## Planted and undone (viewer)
Each fix undone, its test fails: #303, #167 caption, #157, #336 (one change and several), #167/#251/#375 deleted project. d0eda27d2 (another window): nothing failed.
Planted: single custom text in another language (found), caption compared with what is shown (found), unsaved texts deleted though the project stays (found), plugin's check only left out for several changes (found), rename with the old name as its start (NOT found; test on #157, a94b1df60).

## Correction on #143
The suspected loss (a meaning isn't an end of its link) can't happen on #143: Harmony also writes a new state of a link that is deleted already when one of its ends is deleted, so its time moves on. A test with three deletes and two blind restores passes there without a change, so nothing was changed. On #406 a meaning comes back without any delete of a word, so there it was real.

## The fault in the merge of c62bd8bdb (combined only), fixed in 3e5ffe20c
- Place: EntryRestoreService.RemoveThoseThatStayDeleted. PartsHistory.IsMerge asked for DeleteWithMergedChange (deletes a word that others were merged into) and not for MergeChange (merges it).
- Case: a word is deleted; somebody who doesn't know it links it to another word or meaning, or makes it a variant; that one is merged; the word is restored. Effect: the search leaves the word out, and the link is lost, both in the app's sync and in the sync with FieldWorks. The full look brings it back. 4 of the 6 new cases fail without the fix.
- One of 187 random histories with a restore hit it before the fix (seed 392: a link from a word that was merged). With the fix none of 242.
- The same line is on claude/everything, lab-batch32-lane2, lab-review-restore-meaning, lab-reader-308, lab-late-text-on-merged, lab-accessibility, lab-batch31-lane3, lab-shipped-seeds and lab-shipped-setting. #406 itself (claude/restore-meaning) and #143 don't have it.
- Planted in the search after the fix: first state instead of the last (found), variants left out of the equal links (found, by a case added now), merges not followed (found), the meaning not an end (not found: not reachable here, see the correction on #143), merged meanings kept as lost (not found, costs time only), loops and doubles (not found, costs time only). The whole of c62bd8bdb undone: its test fails.

## Only read, not run
- That the page of a deleted word stores its text one tick later: read in EntryView and autosave, the test imitates it. Not tried in the real app.
- #251 and #375: their own copies of the deletion are the same as on the lab, only that one was run.
- Between a plugin's last look and its save somebody can still change the word; the save doesn't use the condition of #399.
- A late link that names a word that was merged INTO the restored one still doesn't come back (known from reader143b).

## Open
- Some restored words with several merges are looked into in every sync though nothing comes back: 4 of 187 random histories before the fix, 8 of 242 with more merges after it. Costs time only.
- unsaved-text.test.ts ran into its 60 s hook limit three times on this loaded machine; green in CI, not touched.

## State, 07:55 UTC
Branch claude/lab-reader31 pushed: 52f6fc8e3 (order check), 24cbd0b60 (deleted project), 5d7bcb88a (merge of #157 with the test a94b1df60), 3e5ffe20c (restore), and one more test. Review records of #143, #149, #157, #167, #251, #303, #336, #375 updated. No CI started.
Ran at the end: 148 sync tests (RestoredPartsRepair, LateMoveSync), 25 of RestoreLatePartsTests, 10 of the order judge, the survey of the order pairs in all twelve timings before the change and in the two changed ones after it, svelte-check without errors, eslint clean on the changed files.
