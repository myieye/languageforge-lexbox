# Reader of batch 32 (claude/lab-reader32)

## My own list, before reading the notes of the merge
1. Two windows on one FieldWorks word: saves now run inside the edit lock and may only await what is finished; any wrapper that really waits throws "can't wait for something else".
2. A save that wins shows what it replaced: custom fields (single text), notes, pictures' captions, variants' comments, a deleted meaning; the page closed in between; the word closed in between.
3. Delete a meaning while the other window types in it: the notice, the restore, what comes back.
4. Restoring a whole word must not bring back what was deleted from it before; order of meanings and subsenses afterwards.
5. Merge, undo, restore on top of each other: the one open notice (deleted, merged, added meaning) and who replaces it; the notice about a real loss stays.
6. History and Activity: "Restored" lines, the filtered move changes, names of parts of words that are gone, several writing systems.
7. Sync: treeIsArrangedLater with a move in Lite and a subsense in FieldWorks; restored parts keep place and parent; a second sync changes nothing.
8. Media: NotUploaded in every place that shows a file.
9. Review marks beside restores and own part saves.
10. The timers of notices: hidden page, keyboard in the notice, phone.

## Ran in the real app (fc22d76ea; CRDT devices A, B with a stand-in server and a FieldWorks project beside them; a FieldWorks project D; two windows each; B at phone size)
- Typing over each other, one after the other and in the same moment: 6 fields and 3 custom ones per project type. The newer text wins, the window that replaced shows the other text at the field; another word opened meanwhile: a message with the text. Fine.
- Page closed in the middle: CRDT: told on reopening. FieldWorks: when the closing page saves last, its text wins and the other window's text is gone without a word (nobody is left to tell).
- Meanings and examples deleted while the other window typed in them, restored from the message, from the history, before and after a sync; whole word deleted after one of its meanings and restored: only what was deleted with it comes back, then the meaning at its old place under its parent. Fine.
- Merge and undo with typing in both words, desktop and phone. Fine. The message goes after 30 s, on a phone too; under the mouse (it appears where "Merge words" was) it waits until the mouse is moved.
- Three sync rounds with moves in Lite and subsenses made in FieldWorks, deleted and restored parts, a word deleted in FieldWorks: server = FieldWorks = replay = both devices, a second sync changes nothing, .fwdata only changed where it should, no dangling references.
- A picture that hasn't arrived: "This picture hasn't arrived yet", and it loads once the other device has sent it.
## Faults found there
1. Activity: "Restored example mto › river" names the meaning; in a meaning's own history "Restored meaning mto" names the word. (#406)
2. FieldWorks project: a deleted word that is restored comes back without its tree: 1.1 and 1.1.1 become 2 and 3.
3. "What changed" at a reviewed word (#309 with #406): after a meaning was restored it listed "Restored example" and "Moved from another entry", which is false.
4. Meaning index of a FieldWorks project (reversal screens with #410): its three reads were the only lists read during another window's edit.
## Fixed (each test fails without its fix)
- 8f1d13697 #406: Activity says to which meaning an example came back (restore-meaning.test.ts). Combined: own history of a meaning.
- [combined] FwData CreateEntry puts subsenses back under their parents when it restores (CreateEntryTests)
- [combined] reversal reads in Cache.Read (ParallelEditsTests, 3 cases)
- [combined] ReviewBar passes the commit's metadata; a restore's own moves aren't listed (review.test.ts, change-summary.test.ts)
## The judge
Right to accept. The flat order is the tree read depth first, so with right parents and every group of siblings right there is exactly one order, the one FieldWorks has. Refusing it would ask for an order that no tree can have. The fallback to the whole list only runs when the list isn't such a walk.
Seen again in the real app after the fixes: a FieldWorks word with 1.1, 1.1.1, 1.2, 2.1 comes back with the same numbers; "What changed" is one line.
## Bugs planted where branches meet
Noticed: one-text custom field compared by language in a FieldWorks save; merge outside the edit lock; tree not arranged later in the sync; second conflict told with the first state; "Restore"/"Undo merge" with typed text not naming what it replaced; a merge message replacing the only way to restore. (6)
Missed: a deletion through the local web API not saved before the answer -> test on #410.
No effect: RestoreLateParts without the restored sense's own id (the sense is in the entry by then).
## Only read
All product diffs of the batch; the hand-solved places with git show --remerge-diff in 8 of 39 merges (UpdateEntry, WordJudge, MiniLcmRoutes, EntryView, SyncContext); of the restore search only the result. A script (/tmp/rd32/lost.py) listed for all 39 the 211 product lines of one side that are nowhere now: each has a newer form. Calls that compile but mean something else: none (UpdateEntry's flag changed its type, ThrowIfAny got a required argument, SyncFull's new option is off by default and only the sync from FieldWorks sets it).
## Open, not fixed
- CI of fc22d76ea: Fork FwLite red, WebKit, changed-elsewhere.test.ts:133 (typing on after Enter), twice. Belongs to #399; another helper has it (notes-note-webkit).
- FieldWorks project: the closing page's save wins over a text that was stored a moment before, and nobody is told. The history has it in a CRDT project; here it is gone. (#399)
- Not run: a real Lexbox, Send/Receive, WebKit, MAUI. Recordings that haven't arrived: only a picture.
## Small oddities
- A message covers a dialog's title at 1280 px, and "See history of meanings and examples" at 390 px, just when somebody looks for what they deleted.
- Deleted parts are at the end of a long list in the history; one has to scroll to them.
- After a meaning and then its word were deleted, two buttons "Restore" are on the screen, for different things. Both do right.
- The alert at a deleted word doesn't say that the last edit wasn't saved, the one at a merged word does. Restore brings it back in both.
- The dialog "Add example" loses the line that names its meaning when that is deleted meanwhile, and only says so when one presses the button.
- What a page typed and saved, and another replaced right after, is told as "not saved" when it is opened again.
## State 10:20 UTC
claude/lab-reader32 at 693b35c4e, pushed. Fork FwLite started by hand: 52945997093, not waited for. Local, at the end: svelte-check clean, vitest of activity and review 190, bridge tests of parallel edits and reversals 84, LocalApiSaveOrder 6 (on #410). restore-meaning and review Playwright 41 of 43 on the loaded machine: two ran into 30 s for loading the first page; they had passed before with the same code (10 of 10).
CreateEntryTests and MergeEntriesTests of the bridge: 170 passed (10:28 UTC). The app's processes and Postgres are stopped; /tmp/rd32 has the scripts.
