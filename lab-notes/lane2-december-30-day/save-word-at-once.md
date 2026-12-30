# Save one word at once (upstream issue 2867)

Branches: lexbox `claude/save-word-at-once` (from develop a4187395b), Harmony `claude/write-in-app-transaction` (from main 836c9ac).

## Is the fault real?
Yes. On develop `UpdateEntry(before, after)` gives one commit per step; red run: 7 of 12 tests failed, the SIGKILL one with the
new lexeme form and new sense order saved and the publication not. Creating a word is already whole: one `AddManyChanges`, one
transaction, also above 100 changes (kill test passed before the fix).

The issue: opened by the author with "collect the changes, write one commit with AddManyChanges"; a second team member: only
update, buffer and flush together in a transaction, not a FieldWorks merge. No objection. (The page was read through WebFetch,
which paraphrases.)

What can stop it halfway on CRDT:
- A publication or complex form type that someone deleted since the word was opened: `AddPublication` / `AddComplexFormType` throw
  NotFound, late in the update, after the texts and senses. Needs a sync between opening and saving. Rare but ordinary use.
- With #281 and later: a link to a sense that is unknown here (`EnsureComponentSenseIsKnown`).
- A kill, mainly on phones: 7 ms for one field, 80 to 100 ms for 20 changed senses, 0.6 to 1.3 s for 80. A normal edit in the viewer
  changes one field, thus usually one step. More steps: dialogs, plugins, bulk edits, edits kept after a lost connection.
- A sync between two steps sends half. The rest follows after the next sync, unless one of the above happens.
- A deleted part of speech or semantic domain doesn't throw. Moving a translation throws before anything is written.
So: low probability, but permanent and synced when it happens.

Viewer afterwards (by reading the code, not run):
- develop: "failed to save"; no retry. `initialEntry` stays the old one, so the next edit sends the whole difference again,
  the steps that were already saved included.
- combined branch: a refused edit is given up, and a message lists all typed texts as not saved, though some were. With the
  fix that message is right. After a lost connection it merges with what is stored, so it doesn't save twice.
- The notify wrapper publishes what it collected also when the update throws. Harmless now (nothing changed), left alone.

## Designs
a) One transaction, commits as today (built).
    SaveTogether: Harmony lock -> own connection, BEGIN IMMEDIATE -> every step -> COMMIT
    contexts made inside (AsyncLocal) use that connection; outside they don't
b) One commit.
    writer collects IChange; reads go to stored data + overlay of what is collected; at the end AddChanges(all)
c) (looked at) a) as a scratch run, roll back, then write the collected changes as one commit. All of b's effects on history, a's
   locks, and twice the work.

| | a) transaction | b) one commit |
|---|---|---|
| Later steps read earlier ones | works unchanged | needs an overlay for sort positions (senses, examples, components), picture on a new sense (`EverExisted`: would be dropped silently), component and variant lookups, standard variant types. Each new step can forget it, and then loses data silently |
| Activity | as today, a row per step | one row per save; nicer, but a different thing to decide |
| Undo (#302) | as today, per step | per commit and object: undoing one field would undo every field of that sense from the same save |
| Note on lexeme forms (#259), author | per commit, unchanged | the note would cover changes it wasn't made for; author the same |
| Reactions (#281...) | per commit, same result as a replay | run once at the end; same rules, other intermediate states |
| Sync, other window | wait for Harmony's lock while it runs; reads go on (WAL) | lock only for the last write |
| Notifications | after the commit, because `UpdateEntry` returns then | same |
| Harmony | couldn't nest: `AddManyChanges` opened its own, and the lock isn't reentrant. +25 lines | none |
| Speed | 80 senses: 550-1070 ms, was 650-1315; 20: 80-90, was 90-110; one field: same | faster (one replay) |
| Formats, old apps | nothing changes | nothing changes |
The team's wish (all or nothing, one transaction) is met by a).  b) can come later for Activity, on top of a).

Risks of a) to review: a step in parallel would share a connection; a step whose failed write is caught and ignored would leave part of
that write in the transaction (none does; checked develop and lane 2). In-memory `:memory:` databases get no lock (as before).
Reading the saved word back happens after the commit, so an update of a word that is deleted meanwhile is still stored on
the deleted word and still reports NotFound, as before (a restore uses such edits).

Not wrapped, because each writes once: UpdatePicture, writing system, publication, part of speech, domain, types.
FieldWorks projects: same kind of fault in memory, no simple rollback; left alone.

## Tests run
- develop branch: SaveAtOnce first 12: 7 red without the fix, all green with it (14 now). 273 related LcmCrdt.Tests green, 24 CrdtEntrySyncTests green.
- Harmony: 516 green, 3 skipped (without the timing tests); format clean.
- Planted bugs, each caught: no Harmony lock, sharing never ends, sharing with the whole scope, AddManyChanges opens its own, no commit; in
  Harmony: lock taken twice hangs AppTransactionTests (killed after 60 s).
- Not run: MiniLcm.Tests (nothing there changed), whole suites, viewer, a phone, Windows, the app itself.
- The first lexbox commit was made with the pre-commit hook off, a mistake against AGENTS.md. The hook's prettier was then run on the one
  file it covers (backend/FwLite/AGENTS.md) and changed nothing. Later commits went through the hook.

## On top of claude/lab-batch24-lane2 (0bb4f4a72), local merge, not pushed
Three conflicts, all "keep both"; resolution in save-word-at-once-lab-resolution.patch (diff against the lab branch):
- HarmonyChangeWriter: #259/#302's AddCommit beside SaveTogether.
- CrdtEntryApi.UpdateEntry: keep `_shown.Value = before` (#259) before SaveTogether.
- Harmony AddManyChanges: Harmony PR 3's TakeStoredTime after the line that opens the transaction.
Must be added there by hand, no conflict shows it: CrdtVariantApi.UpdateVariant has several steps, wrap it (the patch does; without a test of its own).
Green there: 517 LcmCrdt.Tests (variants, merging, restore, version restore, homographs, reviews, lexeme notes, notify wrapper) and
122 sync tests (entries, lexeme forms, variants).
