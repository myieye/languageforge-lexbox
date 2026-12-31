# Third reader of #407 (late edits of merged words)

Worktrees /root/wt/third407 (PR branch), /root/wt/third407-lab (claude/lab-late-merged-on-batch32).

## Step 1: rule from the code alone (written before reading the two notes files)

(draft, see below when finished)
Rule as the code has it (LateEditsOfMerged.TakeAlong + SyncResultsProcessor.TakeLateEditsAlong), my wording, 10 sentences:

1. A device acts only right after a sync that worked, only if it may write, and only on words/meanings touched by the commits that this sync sent or received (after a Lexbox sync also by commits that never got a sync date, so a killed app catches up).
2. For a word or meaning B that is merged now (not deleted with its target), the device acts if it sent the edits of B and did not send the merge in the same sync, or sent the merge and received the edits; for edits from an app older than merging, the device that made the merge acts.
3. It looks only at B's own texts that those commits changed: note, literal meaning, citation form, recordings of the headword; gloss, definition and part of speech of a combined meaning.
4. It takes B's text as it is now and writes it into the same field of where B ended up (chains followed): in place of B's earlier text if that is still there as a "; " part, otherwise after the rest; nothing if it is there already.
5. "B's earlier text" is what the author saw, so an edit of somebody else in the same sync that the author didn't know isn't replaced.
6. A text that was in the target at some time since the merge and isn't any more is not written again.
7. The headword's spelling, a second part of speech and a second recording are never written, only told to the user.
8. Second job: when an ordinary edit and an automatic one (or a text the merge brought) hit the same field of the target and "later wins" dropped one, the device that sent the ordinary edit (for an old app: the device that wrote the automatic one) puts the dropped text after the rest.
9. Every such write is one ordinary commit with the mark TakenAlong; then the device syncs again, at most three rounds.
10. It never runs at replay, never touches deleted things, links, lists or meanings (those follow by themselves), and never removes a text except B's earlier one in sentence 4.
    Verdict on complexity: sayable in ten sentences, but 5, 6 and 8 are each a procedure of their own (LastSeen, FindTakenOut, KeepBesideMerged with two branches, KeepBesideTakenAlong with two roles). Each exists because the plain rule (1-4, 7) LOST texts in the 2nd reader's measurement (34 texts in 160 histories). So the simpler rule doesn't do as well in the numbers; "only tell" keeps nothing by itself.

## Step 2: AllSmallHistoriesTests (LcmCrdt.Tests/Merging), enumerates 7,034 histories; ~0.9 s each on the loaded machine, so the full run is > 1 h. Ordered so that any start is a fair sample; ALL_HISTORIES_MINUTES stops early.

- Sample of 285 (every 25th): devices always equal, second sync never writes. "Twice" in chains: Cid merges A into C, Ann merges B into A (void at replay, B stays alive) - Ann's device had already taken B's text to A, and Cid's takes it on to C: text in living B AND in C. Not a loss.

## Step 4: lab merge eacec396a: NO textual conflicts (MergedTexts.cs moved by rename detection; batch 32 touched only CommitHelpers (1 line) and CrdtFwdataProjectSyncService near it). Order RestoreLateParts -> TakeLateEditsAlong kept in SyncService and LocalSyncService.

## Step 3: mark = Commit.Metadata.ExtraMetadata["TakenAlong"]="true": permanent, synced to everybody, like Template/RestoredEntry/RestoredVersion. Dictionary<string,string?>, so old apps and the server keep unknown keys. Viewer: nothing reads it -> Activity/History show an ordinary edit under the device user's name (no label "automatic"). Undo change/restore version write new unmarked commits; a text taken out that way stays out (FindTakenOut). Old app never acts, so never needs to read it.

- Perf note (not changed): the TakenAlong and SyncDate queries parse the JSON of every commit on each sync that receives something; #406 prefilters with instr(Metadata,'RestoredEntry') > 0.

## FINAL (09:52 UTC)

- #407 head 863b4cef6 (test + fix), lab claude/lab-late-merged-on-batch32 15677c81e (= batch32 03bd5803e + lab-review-late-merged 24e5b747e + cherry-pick + 1 test adaption: the lab's UpdateSyncDate takes commit ids).
- Full run BEFORE the fix: 2,403 of 7,036 histories (33 min cap), table /tmp/claude-0/third407-table-full.md: gone only with 0, kept 690, twice 145, devices differ 0, second sync writes 0. Gloss tokens weren't counted in that run (regex), so two fields rerun: 588 of 654, gone only with 0 (/tmp/claude-0/third407-table-two.md; that one ran with my FIRST fix attempt in the build).
- Fault found: killed between sync and write -> own undated commits count as "sent" again -> KeepBesideTakenAlong put Ann's whole text beside Ben's automatic write, which had been made from it (t00; t04; t03; t00; t01; t03). Fix: skip when a part that the edit added is in the automatic commit's result (= its writer had seen the edit).
- My FIRST fix (only added parts are put beside) LOST a text in AutomaticWritesTests (old app row): parts that an old edit kept, and an automatic write dropped unseen, must come back too. Replaced by the narrower one above. Lesson: that test is a good guard.
- After the final fix: #407 40 tests (LateWorkOnMerged, AutomaticWrites, new one) pass; lab 42 incl. a sample of 141 small histories (0/0/0). NOT rerun with the final fix: the full enumeration, the 244 merge tests on #407.
- Lab at eacec396a (before the cherry-pick): LcmCrdt Merging|Restore 475, FwLiteShared Sync|Merged|Restore 116, FwLiteProjectSync Merge|Restore|LateWork 1109, all pass.
- CI: Fork FwLite run 52940754024 on 863b4cef6 (dispatch). No CI on the lab.
- Open for the coordinator: label "written by the app" in Activity/History for TakenAlong commits (design); instr prefilter for the TakenAlong query; the rest of the enumeration (about 75 min of machine time: ALL_HISTORIES=1).
- Commit trailers name Claude Fable 5.2 (the session's own instruction), not the brief's Opus 5.6.
