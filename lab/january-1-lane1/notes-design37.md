# notes-design37: design review of claude/lab-batch36-lane2 at 6699b82a0 against the fork's develop (a4187395b)

Written January 1, 05:40 UTC. Read only: nothing built, run, committed or pushed. "Verified" = read in the code. "Suspected" = follows from the code, not run.
Paths are under backend/FwLite unless they start elsewhere.

## Read
CrdtMergeApi (whole), MergeChange, Merges, UndoMergeChange, MergeReactions, PassOnMergedChange, EditsJsonConverter, LateEditsOfMerged (1-215),
MergedTexts (1-60), MergedEntries.Find, CrdtFwdataProjectSyncService.SyncInternal (225-330), SyncResultsProcessor (95-155), SyncService (100-125),
FolderSyncService (100-160), EntryRestoreService (270-330), LcmCrdtKernel (model versions, 440-640), LcmCrdtConfig, FwLiteProjectSyncConfig,
CurrentProjectService (120-175), RepeatedMerges, HeadlessServer (40-75), FullRun, fork-fwlite.yaml (matrix and test step), the demo API's save methods,
AGENTS.md of FwLite (lines 270, 309-372). notes-design32 and its fixes, after forming the view.

NOT read, so nothing below speaks for them: the viewer's drafts, waiting edits and autosave (design32 covered them); LexEntryMerge and MergeSync bodies;
the bodies of EntryRestoreService and VersionRestoreService; harmony's SnapshotWorker and CrdtRepository changes; CrdtRepairs; first-sync writes;
the speed work for large dictionaries; LexBoxApi.

## Points, most valuable first

1. **Text typed in a merged word is taken along by one device in one sync, and two gaps leave it where nobody sees it.** Q1.
   The rule (LcmCrdt/Merging/LateEditsOfMerged.cs:92): the device that sends its half later writes the text into the remaining word; for an edit from an app
   before model version 4 only the device that authored the merge does it. The server never does. Restores have a catch-up for everybody
   (FwLiteProjectSync/CrdtFwdataProjectSyncService.cs:123, LcmCrdt/EntryRestoreService.cs:323); late edits have none.
   a) Verified. FwLiteShared/Sync/SyncResultsProcessor.cs:151-155: if TakeAlong throws, the catch returns the results unchanged (still "synced"), and
      FwLiteShared/Sync/SyncService.cs:120 then dates the sent commits. The retry looks only at undated commits (LateEditsOfMerged.cs:57-66).
      Case: device 2 edits the note of word A offline. Device 1 merged A into B. Device 2 syncs, its edit is sent, TakeAlong throws on any one word of
      that sync. The sync says success. The note stays in the hidden A for good. One bad word stops the step for every word of that sync.
      Seen: the word is gone after the sync, the typed text with it, no message. Sure of the path; how often it throws is unknown.
      Cure: in the catch set IsSynced false (as the branch beside it does), so the commits stay undated and the next sync tries again. A few lines and one test.
   b) Verified rule, suspected case. Device 1 merges A into B and syncs. An app from before merges keeps showing A (the merge is unreadable to it),
      its user types a note there and syncs. Device 1 was reinstalled, or the project downloaded again (new client id), or never syncs again.
      Nobody takes the note along; after the old app is updated it hides A too, and no pass looks at its earlier commits.
      The same for every merge made in FieldWorks once RepeatFieldWorksMergesInCrdt is on, because the server is the author.
      Seen: a note typed on the old app disappears from every device and never reaches FieldWorks.
      Cure: let the sync with FieldWorks take late texts along for everybody, as it restores late parts. That needs a rule whose result is the same
      whoever writes it, and would let the "who sent later", arrival order and sync date logic go (about 200 of 443 lines). Several days.
      Cheaper: after the upgrade to version 4, a device looks once at its own older edits of merged words. About a day.

2. **How texts are joined at a merge is written five times, and nothing fails when a text field is added.** Q1, Q4. Verified.
   FwDataMiniLcmBridge/Api/LexEntryMerge.cs (FieldWorks's way), LcmCrdt/Merging/MergedTexts.cs:27-44 (sync), LateEditsOfMerged CarryOver (device),
   CustomTextMerge and JoinedTexts (the merge itself), MergedEntries.Find (recognizes a FieldWorks merge by inverting the join).
   Each lists Note, LiteralMeaning, LexemeForm, CitationForm, Gloss, Definition and custom texts by hand. AGENTS.md:270 says a new text needs a line
   or an edit of the merged word is lost. References have a guard that fails for a new kind (LcmCrdt.Tests/Merging/MergeChangesTests.cs:1617); texts have none.
   Case: the next text field of an entry is added; somebody edits it in a word that the other side merged; the edit is gone on both sides, no test fails.
   Cure: a test that lists every text property of Entry and Sense by reflection and checks each of the five places knows it. Half a day.

3. **Model version 4 holds five features, and two behaviours hang on its number.** Q2. Verified.
   LcmCrdt/LcmCrdtKernel.cs:56-65 and 569-598: links, variants, merges, deletes with merged, homograph numbers all in version 4; 5 to 10 follow one per feature.
   LateEditsOfMerged.cs:149 takes "authored before 4" to mean "this app doesn't take late edits along"; HomographsModelVersion is the same number.
   The constant's own comment says the number changes if versions are renumbered.
   What can't be taken back: every stored change carries the number. If the features go upstream one at a time, each needs its own version in release order,
   and custom fields (5) can't ship before all of 4. An app released at 4 without the late-edit step counts as new, and nobody takes its late texts along.
   Projects that a lab build wrote to keep the lab's numbers.
   Cure: fix the release order and numbers before the first piece is released; give "takes late edits along" its own constant. A decision and an hour.

4. **"An older app" in the tests is this build with one step left out; no CI run sets any of the switches.** Q3. Verified.
   FwLiteProjectSync.Tests/RandomRestoreWithOldAppTests.cs:30-31: the real old program runs only with OLD_APP set. SyncChecks/Simulator/FullRun.cs:
   22 uses of the full-run attributes are skipped without SYNC_CHECKS_FULL_SIMULATION; BothSidesTests.cs:50 runs one merge case in four with the
   repeat setting on. .github/workflows/fork-fwlite.yaml:88-94 sets only the cache folder and the time zone, none of about 25 seed and history variables.
   So what a released app really does with a merge it can't read (snapshots, foreign keys, what it shows) is not run against this build in CI.
   Cure: a manual or nightly job with the full-run variable, the repeat setting on, and an old program built once from develop. About a day.

5. **A device whose model upgrade fails opens anyway, on the old snapshots, and says nothing.** Q2, Q3. Path verified, effect suspected. The switch is on develop already; what rests on it is new.
   LcmCrdt/CurrentProjectService.cs:154 (only a log line). Every sync fixture turns the switch to "throw" (FwLiteProjectSync.Tests/Fixtures/TestingKernel.cs:22,
   SyncChecks/Projects/Workspace.cs:48, backend/Testing/FwHeadless/Services/SyncSimulation.cs:578); the simulator's devices keep the default but never fail.
   Case: the update to version 4 rebuilds all snapshots; on a phone it fails (full disk, a change that throws). The app opens. Merges, homograph numbers
   and copied data are then worked out on snapshots without what version 4 adds, and the device syncs. If the failure repeats, that stays.
   Seen: nothing; this device shows other words than the rest.
   Cure: a visible notice and no writes or sync until the reconcile succeeds. About a day. One simulator scenario with a device in that state.

6. **A merge made in FieldWorks is guessed from what is left.** Q4, Q1. Verified rule, suspected case.
   FwLiteProjectSync/MergedEntries.cs:24-85, with MergedTexts (387 lines) and MergeSync (604). With the setting off it buys one thing: what FW Lite typed in the
   merged word since the last sync goes along.
   Case: in FieldWorks somebody moves the only meaning of a word to its homograph and deletes the word on purpose. All meanings are there, the form is
   the same, notes are empty: it counts as a merge (lines 48-56; the comment at 88 says homographs have no sign). A note typed in FW Lite meanwhile
   appears in the other word.
   Seen: a text in a word where nobody wrote it. Errs to the safe side; no loss.
   No cheap cure; worth knowing that the guess can't be made exact, and that the on setting adds comments and links to what moves on a guess.

7. **The sync with FieldWorks is about fifteen ordered rewrites of "what was there before".** Q4. Verified.
   FwLiteProjectSync/CrdtFwdataProjectSyncService.cs:225-330: swaps, late moves, four merge steps, variants, homographs, custom texts, translation ids,
   media, sense tree. The order is kept by a comment. A new kind of object needs a line in MergedEntries.ApplyTo or the first diff deletes it (AGENTS.md:270).
   Nothing to take out cheaply. Cure for the trap: the same kind of guard test as in point 2.

8. **The viewer's UI tests run merge, restore and conditional saves on a second implementation.** Q3. Verified.
   frontend/viewer/src/project/demo/in-memory-demo-api.ts grew from 981 to 1685 lines. 151 UI test files use it; 7 files in tests/e2e use the real
   backend, and only in fork-everything.yaml. The save that design32 named is three-way now (line 1164).
   Cure: shared case files for merge and undo that both the demo and the backend must pass, as exists for "same text". Two days.

## Looked at and found sound
- A change from a newer app, also one inside a merge or undo, is kept whole and replayed after the update (Merges.Readable, EditsJsonConverter, the converter's catch).
- Chains and loops of merges stop (Merges.Follow); two merges that cross do nothing in the same way on every device, and Activity says "Not merged".
- A delete by somebody who didn't know of a merge brings the merged ones back (MergeReactions.Deleted).
- The checks and the simulator run with the repeat setting off, as production does (RepeatedMerges.cs:12, HeadlessServer.cs:61). The finding of the earlier review is closed.
- The CI matrix covers every test once; only benchmarks are left out.
- Wifi and folder sync run both late steps on the side that started the sync; in each direction one side acts.
- Restored words get their late parts from the server too, with the same result whoever writes.
