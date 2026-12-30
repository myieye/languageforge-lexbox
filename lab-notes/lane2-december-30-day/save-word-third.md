# Third read of "save a word at once": only the second reader's fixes (December 30, 2026)
Read: Harmony 064d755, lexbox 9dd5e0014 to 66ad05cbc. Heads now: Harmony f699c5b, #356 e2e42c6b1, claude/lab-save-word-on-everything 3afa11acd
(has claude/everything 5f0d5495a, merged without conflicts).

## 1. The time of a commit
- Only DataModel.NewCommit makes local commits: edits, imports, attachments, and the FieldWorks sync all go through it. Synced commits keep their own time
  (AddRangeFromSync), and so does the server's rebuild commit. No caller passes a time. Metadata and changes hold no commit time, and nothing returned before
  the write has one. Changes and metadata are still made before the lock.
- A fixed clock in Harmony's tests is used once per commit, as before.
- Backwards: yes with #20 alone. Each scope has its own clock. After a background sync from a device whose clock is ahead, the next edit in an open window
  got an earlier time and the typed text was replaced at once (I wrote a test, 3 of 3 failed). Old fault, on develop too. Harmony PR 3 fixes it, so I added
  nothing to #20. The combined version has PR 3: my tests, PR 3's and #20's pass there together (29). Release PR 3 too; #20 is no worse without it.
- The same time twice: not within a scope. Between scopes only within one clock tick, and never with PR 3. The order stays fixed by the id.

## 2. An edit of something deleted is refused: kept
- Only when the deletion is already on this device. An edit made before it arrives is stored as before and comes back with a restore.
- Only UpdateEntry, UpdateSense and UpdateExampleSentence with before and after. The word's update still accepts texts in a deleted meaning, as before.
- develop's editor: it showed an error before too, though the edit was stored. The text stays on the screen, and Restore stores what is on the screen.
  Leave the word without Restore, and the text is gone, after an error that doesn't name the text. Not silent, but the weakest place.
- Combined editor: a message with the typed text to copy; Restore sends the text again (tests/ui/restore-entry.test.ts has this case with a backend that refuses).
  With the old way that message was wrong, because the text was stored.
- FieldWorks sync: uses SubmitUpdate..., which don't refuse. Plugins compare with the current word first, so they are refused before that. Undo and
  bulk edits don't call these three methods. In the combined version Add words does (added-words.svelte.ts): its next try finds the word gone and has its own
  rules for that (#startOver). I didn't follow the error to the screen.

## 3. The lock
- LockForTransaction now throws when the same flow of calls has it already, with or without an open transaction (test failed first: it waited).
- Work that is started in that flow and not awaited also throws until the lock is released. One existing test did that on purpose to play another window;
  it now takes the lock in a task of its own, its checks are the same. I found no such place in the app.
- Still a hang: a single write (AddChange) after taking the lock but before the transaction is open. Documented on the method. No caller does it.

## 4. Commits another process stored meanwhile
Right. The check is inside the transaction, a batch that is known already changes nothing, and an empty one never gets there. A known batch now takes
SQLite's write lock for a moment. HasCommit was dead code: a new commit always has a new id.

## Run
- Harmony f699c5b: whole suite without timing tests, 525 passed, 3 skipped; format clean.
- #356: SaveAtOnce and comments, 51 passed. Combined: 632 passed, 1 skipped (SaveAtOnce, comments, restore, undo, variants, UpdateEntry); 29 of Harmony's.
- Not run: viewer tests (read only), FwLiteProjectSync.Tests, whole suites, a phone, Windows.
- CI: 52730745116 and 52730871886 cancelled. Started: 52733379127, 52733379182, 52733379118 (#356), 52734778536, 52734879334 (combined).

## Verdict
Ready for the combined app: take claude/lab-save-word-on-everything (3afa11acd) once its CI is green.
