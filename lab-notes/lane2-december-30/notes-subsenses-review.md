# Risk review of #308 (subsenses read-only)
## My own list, written before the PR text, tests and author's notes
(production diff of the backend was seen; description, tests, notes not)
R1 dry run writes for real: CopySenseParents gets the raw crdt api, not the recording one
R2 existing project whose data didn't change: is the copy made? counted, so FwHeadless pushes it?
R3 halfway stop: senses written, parents not -> next sync must repair, also when nothing else changed
R4 old app gets unknown change type (opaque/crash?), later upgrade replays it (model version)
R5 old FwHeadless after new: must not wipe or loop; new after old: catch up
R6 old/any app updates sense: patch must not include ParentSenseId; API/plugin sending a parent (create + update + entry update)
R7 replay from start == incremental
R8 parent deleted/restored/moved to other entry in FW Lite: stale parent -> no loop, no crash, no hidden sense
R9 FW moves + FW Lite moves at once: converges, second sync = 0 changes
R10 sync comparison ignoring the parent: tree-only change in FieldWorks (same flat order!) must still arrive: p(a),b -> p(a,b)
R11 import path (first sync and MiniLcmImport): parents in, resume
R12 first sync of big project: number of changes in one commit
R13 deep tree / long list on phone: indentation eats the width
R14 numbers vs flat order when stale; C# and TS numbering agree
R15 filtered/shown senses (custom views, tasks): numbers computed from full list?
R16 activity: huge entry with tree changes; label numbers; sense only
R17 #138 rule change: e5f95d4f1 changes two expected results

## Results (final commit f4f4a7669)
- R1 dry run: works on a temp copy; planted, noticed. R2/R3/R10: compares absolute states, FwHeadless always pushes at the end. R4/R5: read only, not run with an old app/server. R7: planted Copy() bug was NOT noticed -> test. R8/R9: new theory TreeChangedInFieldWorksAndSensesInFwLite. R11: MiniLcmImport.Import (home page) had no test -> test. R12: 5,001 parent changes: 1.8 s in a CRDT test project, repeat 12 ms (temporary test, not committed). R13: desktop + phone screens fine, no sideways scroll. R14: reorder list contradicted the numbers -> fixed (getNumbers on Reorderer). R15: numbers always from the whole entry; tasks, views and filters don't use the parent (read).
- Format: SetSenseParentChange {EntityId, ParentSenseId} + Sense.ParentSenseId: both needed, nothing to drop.
## Planted bugs
1 never clears a parent: noticed. 2 dry run writes to the real project: noticed. 3 tree read before the sync instead of after: noticed. 4 activity loads senses without parent: noticed. 5 Copy() drops the parent: NOT noticed -> EditingASubsense_KeepsItsParent. 6 home page import without parents: NOT noticed -> ImportFromTheHomePage_CopiesTheTree. (6 planted, 4 noticed.) Real fault, not planted: reorder list with flat numbers; new Playwright test failed before the fix.
## e5f95d4f1: keep
After "a below b" in p(a,b),x the flat list can mean inside or outside p. Before, result depended on which of the two senses the diff moved (moving b above a kept both inside; moving a below b threw a out). Now both give p(b,a), and moving to where it already is changes nothing. Price: from FW Lite a subsense can't be pulled out by placing it just below its last sibling; with another top level sense below, move it below that one and back up. Two of #138's expectations changed for this on purpose.
## Open
Devin at 98d6cab39: 1 minor finding (reorder preview can differ from where FieldWorks puts the sense), accepted, see PR; Fork FwLite run 52614995389 at 98d6cab39; run 52611662142 (56f85e034): .NET + unit green, UI job still running at 21:16.
