# notes-design32: design review of the combined branch at 7c8ef3323 (written 10:51 UTC, December 31)

Read only: nothing built, run, committed or pushed. "Verified" = read in the code. "Suspected" = follows from the code, not run.

Read: brief, notes-design29, b32-section, tracker point 29. Code: autosave.svelte.ts, entry-autosave.svelte.ts, replaced-texts.ts,
drafts.svelte.ts, stomp-guard.svelte.ts, entering.ts, EntryView script (lines 60-260), SubjectPopup script (56-215 and the focus effect),
MergedEntryAlert, unsaved-on-device.ts, try-storage.ts, the demo API's three save methods, plugin-api-adapter (455-480);
MiniLcmJsInvokable (600-760), CrdtEntryApi.UpdateEntry, FwDataMiniLcmApi.UpdateEntry/DeleteEntry, ReplacedValues.cs,
ActionHandlerHelpers.cs (the edit lock), HarmonyChangeWriter.SaveTogether, MiniLcmApiNotifyWrapper (top), EntryRestoreService (outline only).
Commits read: ac2bf9b91, 87e160d08, a841fe354, 8fa7eeb49, 1ecac3a49.
NOT read, so nothing below speaks for them: restore against merge and the sync (EntryRestoreService bodies, LateMoves, MergeSync),
subsenses in the sync (#308), the reviewed mark (#309), add words, NewEntryDialog, EditEntryDialog beyond its save lines,
whether a wrapper waits for something inside a FieldWorks edit.

## Points, most valuable first

1. **A refused save can stay behind without a redo and, since 87e160d08, without a message.** Verified in the logic, suspected as a case.
   autosave.svelte.ts:121 (`#recover` returns when the first kept edit is still `sent`), 140-144 (`#send` returns after that without
   settling), 163 (the earlier edit settles and leaves the refused one), 214 (`interrupted` leaves out `refused`).
   Case: edit 1 of a word is sent and fails with an error other than a lost connection; `#send` waits at 159 for a load, and edit 1 is
   still first in the list as `sent`. Edit 2 of the same word (dialog or task, `onlyIfUnchanged`) is refused in that moment: status
   `refused`, `#recover` returns at 121, `#send` returns at 144. Edit 1 then settles with `[edit 2]`. Nothing redoes edit 2 until the
   next save of that word, a restored connection or a reload. Before the commit it counted as "not saved yet"; now nothing says so.
   The text stays in sessionStorage and is gone when the tab closes. The same if answers arrive out of order.
   Cost: one typed text, rarely. Cure: in `#settle`, if the first one left is `refused`, call `#recover(id, left[0])`; one line and one
   history in autosave.svelte.test.ts. Sure of the code path; not sure how often the timing happens.

2. **Plugins still look first and save afterwards, with the unconditional save.** Verified.
   plugin-api-adapter.ts:456-477: `check` loads the entry and compares, `apply` calls `api.updateEntry(before, after)`, which is
   MiniLcmJsInvokable.cs:634 with `onlyIfStill: null`. It is the only caller of that method in the viewer.
   Case: a plugin's edit is checked, somebody else's save of the same field lands, the plugin's save replaces it. Nobody is told.
   This is the gap that #399 closed everywhere else, and a fourth rule for "somebody changed the same text".
   Cure: `apply` calls `updateEntryIfUnchanged` and turns null into the conflict error it already has. Then the unconditional
   `UpdateEntry(before, after)` can leave the JS interface (the demo API keeps its private one). Cost: about ten lines and one test;
   plugins that relied on winning get a conflict to retry, which their prompt already describes.

3. **The rule "what did the edit replace" is written four times now.** Verified.
   merge-edit.ts (viewer, three-way), ReplacedValues.cs (backend, decides), replaced-texts.ts (viewer, says which texts to show;
   its comment says it is the backend's rule for texts), and the demo API (in-memory-demo-api.ts:1163-1178, whose comment says it
   replaces more than the real one). Only "is it the same text" has a shared fixture (same-text.fixture.json). A field that
   ReplacedValues compares and replaced-texts.ts doesn't list (morph type, part of speech, semantic domains, links) is replaced with
   `replaced` returned and nothing shown: entry-autosave.svelte.ts:38 shows only texts. That is by design for non-texts, but nobody
   is told that a part of speech was replaced.
   Removing one: replaced-texts.ts could go if the backend returned the replaced keys and texts with `SavedOver` instead of the whole
   entry. Cost: a record of (part, field, writing system, text) in ReplacedValues, half a day; gain: one rule less to keep equal, and
   non-text fields could be named too. Otherwise: extend the shared fixture to before/after/current cases for all three.

4. **UI tests of the replaced-text note run on a save that behaves differently.** Verified, and written in the code itself.
   in-memory-demo-api.ts:1150-1160 puts the whole `after` in place; the backend writes only what differs from `before`.
   So in the demo a save in the open word also undoes other people's changes to other fields, and the tests can't see whether the
   real save keeps them. Point of design29, still open. Cure that is cheap: let the demo's `updateEntry` store
   `mergeEdit(before, after, current).merged`, as its `updateEntryIfUnchanged` already does at 1167.

5. **ac2bf9b91 (when the note goes away): no fault found by reading.** Verified by walking five histories through stomp-guard.svelte.ts.
   What it means in use: a note that appears while the user is in the field stays until they leave, come back and type; typing on
   in the same field for minutes doesn't remove it. That errs to the safe side. Two things to know: the flags are not reset where
   the text is cleared directly (lines 37 and 112), which is harmless today because `#setReplaced` resets them; and
   `enter()` followed by the first key removes a note at once if it is older than five seconds, even if the window was in the
   background all that time and focus came by Tab, not by the window (entering.ts keeps only the window's return apart).

6. **8fa7eeb49 and 1ecac3a49 (unsaved text in the notice after a merge): one gap.** Verified.
   MergedEntryAlert.svelte:33 leaves recordings out, and 56-60 then shows the sentence that tells to copy the edit with nothing to
   copy. The same when the unsent edit changed no text (part of speech, a link). Cost: a misleading sentence, no loss beyond the
   known one. Cure: another sentence when there is no text.

7. **a841fe354 (focus in a task to record): depends on the order of fields.** Suspected.
   SubjectPopup.svelte focus effect: the target is the first of "add recording" buttons and empty text fields in document order.
   If an optional empty text field is drawn before the recording field, the focus goes there. If the recording exists already,
   there is no button and the first empty text field gets it. Not a loss. Not checked against the order tasks really draw.

8. **Known limit with a cheap cure: an edit that waits for the connection isn't kept apart by user.** Verified.
   entry-autosave.svelte.ts:44 keys by type and code; drafts.svelte.ts:81 adds the user. try-storage.ts:10 reads only the first
   three parts of a key, so a fourth part for the user before the id needs no change there. What it costs: the first user's waiting
   edit is then not redone by the second one and dies with the tab, so decide which is worse before doing it.

## Question 1, what I can say
- Save rule against the edit lock: comparing and saving are one step in both kinds of project (FwData: one edit under the write
  lock, ActionHandlerHelpers; CRDT: the transaction lock in SaveTogether). The retry in UpdateEntryOverNewer starts a new edit each
  time, up to 20. No clash found by reading.
- Drafts against replaced text: a task draft keeps before and after and is merged three-way when it comes back
  (SubjectPopup restoreSkipped), so it names its start. The other draft kinds are new things. No clash found.
- Settings: the simulator, workspace and tryout take the merge setting from the environment and default to off, as shipped.
- Restore against merge and the sync: not read. This is the hole of this review.

## Question 3, the ten of notes-design29
1 simulator with the setting off: done. 2 one table of the three answers: not checked beyond one docs page naming it.
3 one place that forgets device-local stores: done (unsaved-on-device.ts). 4 no default for the condition: done.
5 shared fixture: only for "same text"; open, and a third copy of the rule came (point 3). 6 model versions: constants unchanged,
4 to 10, next 11; whether the order is written down for the owner: not checked. 7 the two repairs: said to be done by the tracker,
not read. 8 frozen picker: done (literal arm back, restore uses the free picker). 9 open-entry class: open, EntryView is 740 lines.
10 named inputs in the sync: not checked. The demo API named there: open (point 4).
