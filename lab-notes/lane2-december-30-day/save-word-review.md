# Independent review of "save a word at once": lexbox #356 and Harmony #20 (December 30, 2026)

## My risk list, written before the tests, the descriptions and the author's notes were read

1. A failed save still publishes "entry changed" (the notify wrapper publishes on dispose, also when it throws). The viewer then
   reloads the open entry from the database. After a rollback that is the old state, so all typed text would vanish.
2. Two saves at once in one window share the wrapper's one list of pending notifications: the first to finish publishes the
   second one's changes before they are committed, or the second publishes at once. The readers would load old data and never refresh.
3. A commit's time is taken before the lock. A writer that waits for a whole word save gets a time before the word's commits, but
   is committed after them. A sync in between tells the server a later time: a server that compares only times never gets it.
   Same between two processes, where SQLite's lock is the one waited for.
4. Harmony's lock does nothing in any transaction the app opened, also for apps that never took the lock.
5. A writer without Harmony's lock (role, last user, read marks, local resources) waits inside SQLite, blocking its thread. If the
   save needs that same thread (the UI thread), 30 seconds of freeze and an error. Only if the save really yields.
6. Something inside the save opens a new scope and writes: it would wait for the lock its own caller holds, forever.
7. A failed write that is caught inside the save: its first half is committed with the rest.
8. A deferred (read) transaction that becomes a write one: "database is locked" at once.
9. Work started inside that outlives the save uses the closed connection, or joins the transaction in parallel.
10. Foreign keys are checked at the very end: the whole word fails there, not at the step.
11. After a rollback: clock, change tracker, search table, collations, project data, the next edit.
12. Snapshots after a shared transaction differ from a full replay.
13. Update paths that aren't wrapped: pictures, writing systems, custom views; on the combined app variants, links, merging and more.
14. The lock is held for a whole word instead of one step: other windows wait longer; slower for large words.
15. A sync in another process reads or uploads uncommitted commits.

## What came of each
1. **Real fault, fixed** (#356). In the browser with the demo project: after a failed save plus an "entry changed" event, the typed text was gone;
   without the event it stays, and the next edit saves both without doubling. The author's note called this harmless. The event was
   sent when a step before the failure reported something, like a link or a deleted meaning.
2. **Real fault, fixed** (#356). Shown with two updates at once: the entry at the other end of a link was reported before it was saved, and never again.
3. Real, but older: also on develop. #20/#356 make the wait longer (a word instead of a step). Harmony PR 3 (stamp commits after stored history)
   fixes it, because it takes the time inside the transaction. Such a commit still syncs with peers that compare count and hash; one that only
   compares times can miss it. **So release PR 3 with #20.** Fixed in the combined version, where PR 3 is in.
4. **Real change for other apps, fixed** (Harmony #20): an app with its own transaction and without the new lock had waited for other writes, and no
   longer did. Now the lock is skipped only while somebody holds it through LockForTransaction.
5. Waits, no error: 13 kinds of parallel work for 20 s, with one lock and with two locks (like two processes, but simulated in one): no "database is locked", no deadlock.
   With two locks one sync sometimes fails with "UNIQUE constraint failed: Commits.Id", on develop too: Harmony looks for known commits before it begins
   its transaction, and the other process stores the same ones meanwhile. The next sync is fine. Not fixed; it belongs in a Harmony change of its own.
   Writers without Harmony's lock poll in SQLite; under saves that never pause they waited up to 11 s (3.5 s before), of the 30 allowed. On one thread
   it works too: a save doesn't yield once it has the lock.
6. None found: nothing inside an update opens a scope. Checked on develop and on the combined version.
7. None found. CrdtMediaApi.SaveFile catches, but no update calls it.
8. No: the transaction starts with BEGIN IMMEDIATE. Planting a deferred one was caught by no test; there is one now.
9. Works; the author's test covers it. Beware in tests: work started with Task.Run inside an update joins its transaction.
10. By design: rolled back whole.
11. Fine: after hundreds of rollbacks beside other work, later edits work, no two commits have the same time and counter, the search finds every word.
12. Equal to RegenerateSnapshots, and to the other side of the sync, after about 2200 commits.
13. See "Combined version".
14. Median for a word with 30 changed meanings: 126 ms (346 ms before; 176 and 499 in another round). One field: 7 to 14 ms, as before. The machine was busy.
15. No: other connections see nothing before the commit.

## Devin (one review of each)
- #356 at f090d245b: an update of a meaning or example that someone moved was saved and then reported as failed. Older than #356. Fixed: the result is
  now read before the commit. An update of a deleted one is still stored and reports NotFound, on purpose, because a restore uses it.
- #20 at 6f143a4: (a) a sync with the same context inside the transaction sends commits that can be rolled back: fixed, it throws; (b) other writes on the
  same context join the transaction: true for any shared EF context and also before, documented. FW Lite isn't affected: its contexts follow the call.
- The fixes after these reviews (b26da7dc8, 29d0ff4) were not reviewed again.

## Planted bugs (9; chosen before the tests were read)
Caught: no Harmony lock, commit on failure, sharing never ends, sharing for the whole scope, Harmony's lock taken again (hangs), and each of the three updates
not wrapped. Not caught: a deferred transaction (test added, catches it). Two more in the script (AddManyChanges with its own transaction, no nesting)
were not run: the author had planted the first, and nothing nests today.

## Combined version: claude/lab-save-word-on-everything, e188e0b83
- From origin/claude/lab-batch24-final. Conflicts in 5 files, both sides kept. #356 is merged twice.
- UpdateVariant: failing test first, then wrapped, in the API and in the notify wrapper.
- Other paths: merging, its undo, restoring an entry or a version, and pictures write one commit. Custom fields, the reviewed mark and links write one
  AddChanges call. Reactions run inside Harmony's replay, thus in the same transaction. Nothing else in the user's paths writes twice.
- Only a sync does: SubmitMergeEntries writes a second commit when a link would close a loop, and SubmitCreateVariant several for a link that
  exists already. A stop between them is picked up by the next sync by design; I didn't test that. Left alone.
- Viewer: a refused edit is taken back and its text shown to copy (existing tests, 16 of 27 in unsaved-edits.test.ts ran green before my time
  limit, both refusal tests among them). The message is now true: nothing of it was stored.

## Tests run
- #356: 80 related tests at the final code; Harmony: 520 passed, 3 skipped, without the timing tests. Combined: 901 related tests before the last
  two fixes, 152 after them.
- Not run locally: FwLiteProjectSync.Tests, MiniLcm.Tests, real second process under load (only two locks in one process, and the author's kill
  test), a phone, Windows. The Harmony fork starts no CI for #20; "Fork Harmony" on #356 runs the same code.
- CI: see the report. The probes: save-word-review-probes.cs.txt.
