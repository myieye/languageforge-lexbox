# Second independent read of "save a word at once": lexbox #356 and Harmony #20 (December 30, 2026)

## My risk list, before notes/save-word-review.md and the descriptions
1. Told "failed", yet saved: the result was read outside the transaction, or thrown after it.
2. A commit's time is taken before the lock and before SQLite's lock (threads, scopes, processes).
3. A sync checks for known commits before its transaction: another process stores the same ones meanwhile.
4. Each scope has its own clock and knows only its own times.
5. The Harmony lock is per process and per connection string; between processes only SQLite's counts.
6. Work that is started inside and outlives the save; notifications on a list that is already sent.
7. Writers that don't take Harmony's lock poll SQLite and block their thread.
8. Caches filled inside a transaction that is rolled back. (Checked: an update writes nothing that one of the caches holds.)
9. A kill at any moment, also while a project opens.

## Found and fixed (each with a test that failed first)
1. **Reported as failed, yet saved** (#356, 117d3ab26). An update of a deleted word, meaning or example stored its commits and then threw NotFound. The author and
   the first reader kept that on purpose ("a restore uses it"). I changed it: the restore tests only need edits made where the word still existed; the
   newer editor treats such text as not stored and brings it back itself, so a restore could have added it twice. The result is now read
   inside the transaction for all three (and variants in the combined version), which is also less code. Easy to take back if somebody wants the old way.
2. **The time of a write that waited** (Harmony 064d755). See below.
3. **A sync beside another process** (Harmony 064d755): it looked for known commits before its transaction. Only delayed, never lost: the batch is
   rolled back whole and the next sync sends it again. Fixed by moving the check into the transaction (3 lines).
4. **Marking a comment as read** blocked its thread inside SQLite (277050c21), see "Waits".

## Does Harmony PR 3 have to go with #20?
True as it was: AWriteThatWaited_IsNotMissedByAServerThatOnlyComparesTimes failed for AddChange and AddManyChanges. The random test found it too: 4 of 278 commits
earlier than the one stored before. A server that compares count and hash gets the commit at a later sync.
Now not needed: NewCommit is called with the lock and inside the transaction. That fits the ordering rules: order stays (time, counter, id), nothing is
restamped, a commit just gets its time later. On SQLite the transaction takes the file's lock at once, so this also holds between processes.
What only PR 3 does: a commit is later than one another scope or process synced from a device with a clock that is ahead.
Same text as PR 3 on purpose. A merge conflicts in DataModel.cs and CrdtRepository.cs; result: add TakeStoredTime, keep `repo.IsInTransaction ? null :`.

## The random test (RandomSavesTests, fixed seeds)
- SeveralWindowsAndASync: 3 windows, a colleague's copy that is edited, a sync. 4 to 6 s.
- OtherProcessesThatAreKilled: real second processes, one that edits and one that syncs, killed at random. 21 to 27 s, 88 s on a very busy machine.
- 6 green runs of both since the fixes (one of them on the combined version). Planted: no transaction, commit on failure, notifications kept on failure. All three caught by both tests.
- Between threads the seeds don't fix the order, so a failure may not repeat exactly.
- Not done: FW Lite Web itself as the second process. The second process is the test project with the app's own services.

## Waits of writers without Harmony's lock
Who: comment read marks (the only ones a person waits for directly, and on the UI thread in the desktop and phone app), the local file entry of an attachment
(background thread), last user, role, sync date, server address (all in a sync or a menu action), the search index rebuild.
Measured with a read mark while words with 30 changed meanings are saved (busy machine, 40 marks each, one round):

| Pause between saves | Median | Longest |
|---|---|---|
| 1 s | 1 ms | 0.2 s |
| 1 s, 150 meanings | 2 ms | 2 s |
| 0.1 s | 0.15 s | 0.6 s |
| 20 ms | 0.8 s | 3 s |
| none | 4.8 s | 30 s, then "database is locked" (3 of about 13 tries) |
| none, a commit per step as before #356 | 0.6 s | 7 s |
| none, with the fix | 1.8 s | 3.4 s, about one save (each took 2 s then) |

So 11 s wasn't the limit. A person who types never notices. A plugin that saves many words in a row could. Read marks now take the lock. The others still poll;
an attachment could fail that way after 30 s. Harmony's CrdtRepository.AddLocalResource could take the lock too (one line each); not done.

## Seen, not from this change
- A kill during MigrateAsync leaves a row in __EFMigrationsLock, and then the project never opens again, for any process. Found by the random test. Already
  fixed in the combined branch (2d4976afb), not on develop. The test kills only once the file is open.
- "Fork Harmony" failed at e188e0b83 only in a timing test (10000 snapshots: 52 ms instead of 25). Same test green on claude/everything and #356. Look at it if it fails again.

## Simpler?
The design is right for what it does. The only thing I made smaller is reading the result inside. LockForTransaction + LcmCrdtDbContextFactory are both
needed: Harmony doesn't own the contexts. The trap is that the lock isn't reentrant: MarkAllRead in the combined version calls another method that
locks, and the merge put a lock in both without a conflict. Fixed there; watch for it in later merges.

## Combined version: claude/lab-save-word-on-everything, 36822f21b
Has all of claude/everything (ed81b7891). 3 files with conflicts, both sides kept. UpdateVariant reads inside too, with a test.

## Tests run
- Harmony 064d755: whole suite without timing tests, 523 passed, 3 skipped; format clean.
- #356 at 277050c21: 68 (SaveAtOnce and comments); 138 of FwLiteProjectSync.Tests, 1 known skip. Existing sync tests call only the single-field updates of
  CRDT, so I added one that saves a whole word at once and syncs it to FieldWorks. After that only a timeout in a test changed.
- Combined: 207 at 6752722b2 (same product code as the head), and 272 others before my own time limit cut that run off, none failed.
- Not run: MiniLcm.Tests, Sena3 tests, whole suites, viewer, a phone, Windows, Harmony's tests in the combined version (CI does).
