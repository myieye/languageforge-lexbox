# notes-batch34 (start 15:43 UTC, December 31). Worktree /home/user/wt/batch34, branch claude/lab-batch34
## Own list of what could break (written before the judge's notes were read)
#420 font: 1 font set in FieldWorks has no role / sits in the user's own settings (.ulsx), which win over the file; 2 empty or null font from CRDT; 3 names that differ in case; 4 several fonts with the role; 5 the machine-wide store hands the font on to other projects; 6 two devices, later S/R brings the role while own settings name the older font: old font back into CRDT or a change each sync; 7 FwLite's font for a writing system made in FwLite (not written on create) counts as a change each sync; 8 features/size of the old font lost; 9 undo/observers of the font list (IsChanged) so the file is really written
#200 rules: 1 store on this machine has newer rules than FwLite and isNew overwrites them; 2 the same code in vernacular and analysis (second create not new); 3 deleted as vernacular only, still analysis; 4 rules that were removed in FieldWorks just before; 5 rules invalid; 6 audio
Checks: 1 a rule that expects a change but accepts any; 2 a count allowed without limit; 3 both sides equal but both wrong
## Part 1 (16:08 UTC)
- #200 406d61307: FAULT: rules changed in FieldWorks and the writing system deleted before the next sync: the older rules of FwLite came back. Now those of the deleted file (WritingSystemStore/trash), unless the store has a newer version. Tests: RulesThatFwLiteNeverGot..., AWritingSystemDeletedOnceMore... The judge's test takes the trash file away now, as FwHeadless never has it.
- #420 f736ee63d: FAULT: liblcm notes the font of each saved writing system in <user>.ulsx, which wins over the file. After FwHeadless saved a writing system, a font changed in FieldWorks never came to FwLite again. FwHeadless deletes its own .ulsx before it opens a project. Also: empty font made a <font> without a name. FontSyncTests only in batch34 (develop's fixture has no real files).
- Checks: two loose places closed (RawComparison: what is in a reference that links nothing; ReplayScenario: both sides after a corrected homograph number). Fonts: libpalaso takes the first font without marks as default, so "the only font" is right. Sorting rules: stored less than takenBack can't pass (SidesDiffer or Echo).
- merged: lab-replays-3, #200, #420, lane3 db98160ba, #419 (one version), lane2 at 81119d2aa
## State at hand-back (17:25 UTC)
Head b0a8c63a4, pushed. CI: FwLite 53006728390, API 53006731097, UI 53006733595, Harmony 53006736192, everything 53006738608. b34-section.md, b34-rows.md, b34-changed.md written; b34-gen.py for the rows.
Replays (/tmp/run/r6, built before b1b51fdc5, which is only a test): 48 of 48 green, st.py shows them. m0.log: the merge commit's own tests and 78 checks.
Plants: (1) type taken out of a variant reference that links nothing and that FLEx deleted: unnoticed with 744b8495a, red now. (2) a corrected homograph number is wrong in FwLite only (e861825e69ec, f188666e6051): the second sync showed it already, SidesDiffer says it at once now.
Playwright: about 700 in Chromium; red ones were the first tests of a cold Vite server (30 s), audio-in-fields:363 and edit-keeps-its-start:138 under load; all pass alone.
#200: browser test long-select:30 red once in its CI, job started again.
Open: FontSyncTests only on the combined branch; when #420 reaches develop with real files in SyncFixture, take it along. FieldWorks writes files with several fonts marked as default (seen in the public project); the first one counts. #132 needs the changed checks (744b8495a and the commit after eb9c1717e here).

## Second round (18:14 to 19:27 UTC): CI red on b0a8c63a4
Head e0e22f30a, pushed; CI FwLite 53024941073, API 53024943548, UI 53024946049, everything 53024948456. b34-*.md up to date.
Causes are in b34-section.md. word-list-keyboard: bits-ui focuses an alert dialog by a timer after it opens; a click before that leaves the focus on the closing dialog, then on nothing. Only a script is that fast.
Whole-project check: the lead "only an abbreviation is edited" is wrong, the test sets Font = Arial too; WritingSystemInBothLists_EditedInFwLite edits only an abbreviation and has no font change.
#407: 288f81ad3 lost a late edit that the device sends for somebody else (sync nearby cut off, then first upload). Shown red with 8928f428e; lane 2 had cured it itself meanwhile (f8c85f1bd, 06a29aefe), so nothing of mine is on #407. With those two on top, 67 merging tests (LateWorkOnMerged, small histories, AutomaticWrites, RandomMerge) and 7 sync tests passed, on a state that isn't in the batch. The gap that the second reader found isn't covered by them.
merge-words:72 (Chromium) once over 30 s at load 20, passes alone in 5 s. restore-version, merge-words, restore-entry ran in both browsers on the state with lane 2's part only.
Nobody but its author has read: 6237db31d (#355), the test changes, e32426646, 0b49ca908.
