# notes-ci25 (start 11:59), claude/lab-ci25 on claude/lab-reader25 702d824cc

- E2E 4 rows: not just "no room". virtua adds its buffer only once measured rows > viewport and checks that only on a row resize. Card comes after the first 4-5 grey rows -> list shrinks -> no buffer until a scroll. Demo test with 'demo-default-view-held' failed the same way (4 rows), itemSize fixes it.
- Single device tests pass because the first one leaves a project behind, so the device counts as existing.
- Next E2E failure would have been "removed from the project": says "No access to this project" since #348. Fixed.
- DataConnection x4: gone by 078727934 (link names use the first language with a headword); logging unchanged, simulator entry (no text at all) stays.
- Subsenses: 594857a4001e is clean (0, not 1). 46de7b5cf060's last one: new subsense, its parent moves in the same sync into an entry that is new too. FwData creates the entry with the subsense first, parent not there yet, remembered parent was thrown away -> top level in FieldWorks. Nothing lost but the nesting. Fixed on #308 ba600305d (2 of 4 new table cases failed first; 59 sync tests pass), merged into claude/lab-ci25. Replay now without subsense findings, block removed from the list.
- 157 list tests (Chromium) pass with itemSize, 12 of first start.
- Running: all normal replays (ci25-rep.log), then the simulator without FaultScenarios (ci25-sim.log), then 32 others (ci25-others.txt -> ci25-oth.log).
- All 26 normal replays pass locally with the corrected list. 32 others: no subsense and no ErrorLogged finding; unlisted ones are of kinds the list has for other commits (deleted links, variants, abbreviations), and one new kind: LexEntry.DateModified (nothing else changed) x1 in c53a530d84e1, only a date.
- Simulator waits for a slot. Kind run of claude/lab-ci25: 52752327876.
- Kind run 52752327876 at 8642996a2: all jobs green, 11 of 11 E2E at the first try. 8fd9eb162 after it changes only a test.
- 56 others: 20 with unlisted findings, none about subsenses or logged errors. Kinds not on the list for any commit: LexEntry.DateModified (nothing else changed), NotApplied LexEntryRef.(created) and LexEntryRef(variant).(deleted), Echo delete:ReversalEntry, LexExampleSentence.Example (EmptyVsMissing). Not traced.
- Simulator stopped by me before its end, no failure so far; the scenario that expects two logged errors passes, so logging works. CI has it: Fork FwLite 52764315906.
