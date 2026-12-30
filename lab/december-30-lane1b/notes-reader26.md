# notes-reader26 (start 17:22 UTC). Worktree had to be created: /home/user/wt/reader26, claude/lab-reader26 from 0f5bfe3a7.

## What could go wrong (written before reading the diff)
Rich text direction
1. Known direction but dir is lost after an update of the props (writing system changes, or editor is re-created)
2. Unknown direction: auto takes the first strong character of the whole editor, not per paragraph; empty field: which side do caret and placeholder take
3. Read-only shows a different direction than the editor
4. Lists (entry list, history, diff) use another rule than the editor for the same text
5. dir on wrapper AND on ProseMirror element: inner wins
6. Plain text inputs (lcm-input, wysiwyg) differ from rich text; textarea/placeholder
7. Mixed runs: spans of other writing systems within a field need their own isolation
Pictures
8. Two devices each move a picture to the same gap: same order number, order differs between clients or flips after rebuild
9. Move after a picture that the other deletes / moves to another sense
10. Restore puts several in one gap: order from doubles gets exhausted; ties
11. Sync CRDT->FwData: order of pictures moved, plus add + delete + move in one sync; second sync must be zero changes
12. "place chosen in the replay" depends on what is there at that moment: snapshot cache vs rebuild differ
13. Old change json without position; position that names a picture in another sense
14. The write after the restore ("right place written after with reorder") runs in different transaction / is lost when it fails
Search #143 / links
15. rewritten search misses late parts: components, variants, examples, pictures, translations, deleted twice
16. search brings back what somebody deleted on purpose, after or before the restore
17. A link whose sense moved into the restored word: sense id then belongs to another entry; ComponentSenseId/ComponentEntryId disagree; duplicates; link of word to itself; cycles
18. Search runs twice / two devices each run it: duplicates
19. perf: loads all entries
#379-#382
20. list with photo/sound: requests per row, stale after edit, object URLs leak; button inside row activates row; rtl
21. history of meanings: wrong author/first row
22. add button in page: readonly / no-permission, small screen, focus, keyboard

## State 18:14 UTC
- FAULT A (merge of #143 into the combined branch, d04554791): a component link to a meaning that somebody moved into a word while that word was deleted stays lost after the restore. #143 itself has the right rule (isToRestoredSense, componentEntryId), the merge dropped it. Only the lab branch needs it.
- FAULT B (#383 x #260 x #370, combined only): pictures don't have the rules for a neighbour that is gone; a picture put first in FieldWorks goes last, FieldWorks is changed by the sync.
- FAULT C (#308 x #380): list of histories numbers subsenses 1,2,3 instead of 1, 1.1. Whichever merges second needs senseNumbers in history-parts.ts.
- FAULT D (#366): English text starting with an Arabic word was rtl in the history (DiffText). #366 has the same fault; cherry-pick conflicts (DiffShell wsId of the combined branch, test file not there): one line each in DiffText and DiffMultiString.
- Planted: custom field/reference direction dropped: unnoticed here, but the newest #366 (cd8bdda2d) has the test. History race check dropped: unnoticed, test added (c61a254b0), belongs on #380, conflicts there with custom-field parts of the test helper.
- Oddities, not fixed: merge screens (MergeChoice, MergeResult, MeaningSummary extra fields), review list and heading use dir=auto although the writing system is known. Two pictures with one position (added by two offline devices): nothing can be put between them, as for meanings. More than 50 new pictures under a deleted meaning still halve the space.

## End 19:02 UTC, head 4ddff0dbe
- FAULT E (same merge): when the word with the link was deleted too, the second restore looked only at the entry that the deleted link names. For variants the same. Fixed f6233cb25.
- Planted 9: the direction of single-writing-system rich text and the check for a late history went unnoticed (first: test is on the newest #366; second: new test). Noticed: old rule for links, entries of senses not searched, changes not searched, moves not looked for, picture change keeps MoreToCome. No valid run: 6 (moved picture without its reorder) and 7 (isToRestoredSense), their binary had been replaced by a clean one.
- The picture fix 94d5b6406 is the same fault that the helper tryout27 is fixing in OrderPicker.cs/CrdtPictureApi.cs (PickFreeOrder, for #260). Theirs covers more (two pictures with one position). Take one of them, keep both sets of tests, and the check here that a picture that is there already isn't moved.
- c61a254b0 and the commit before it: 822b2697e carried a temporary Playwright config, taken out in the last commit.
