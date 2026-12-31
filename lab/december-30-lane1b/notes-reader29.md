# notes-reader29 (start 23:57 UTC Dec 30). Worktree reader29 (created by me from cf71a9d75), logs /tmp/run/r29
## Own risk list, written before the diff
Save refused (#399):
 1 example moved to other word (alone, or its sense moved within a word): check skipped -> silent overwrite. CRDT + FwData
 2 example whose sense moved: compared under new sense?
 3 sense moved, then deleted / entry deleted: answer?
 4 field that is absent on base vs empty vs whitespace, NFC/NFD, rich text spans; false refusals
 5 refusal in the middle of a save: half of it written? (atomicity) audio, pictures
 6 order-only / non-text changes (pos, semdoms, components) falsely refused or silently overwritten
 7 CRDT check outside the write lock: race with sync
 8 undo of a refused save; undo of the save that used the flag
#391: 9 text brought twice (on second sync, on retry after a crash), 10 to a sense that also was merged, 11 with setting on -> double join, 12 undo of the merge afterwards doubles text, 13 #385 late move + #391: sense moved out not deleted, 14 example/sense typed new in the merged word, 15 word merged away twice (A->B->C)
#284: 16 kept empty reference: restore creates 2nd ref; 17 merge of the variant / of the main word with kept ref; 18 re-import as something; 19 reference with only type kept, blocks the deletion of a complex form
#370/#383: 20 author tie rule differs between replay and snapshot; 21 order at the end/beginning; older client
#390/#392/#400: 22 new save flag not passed by autosave after the dialog -> overwrites or endless refusal; 23 base text after first save is stale -> refuses own text; 24 dialog kept after teardown opens twice
Merges: 25 dropped lines, dup tests, generated TS types stale, i18n
- Added by coordinator: tests/ui/add-meaning-drafts.test.ts:224 red in WebKit run 52862195915 (click times out): real or test?
- 00:06 PROVED+fixed: example moved alone into other word overwritten/deleted (CRDT); part of speech/custom texts of a moved sense overwritten in FwData. ReplacedValues.WithWhatMoved, both backends. To port to #399 (claude/save-names-its-start).
- WebKit add-meaning-drafts:224: test race: fixed delay 1.5 s was over before slow WebKit clicked Cancel; button was enabled and uncovered. Test holds the answer now.
- Extending RandomMergeSyncTests with moves by Lite (#391).
