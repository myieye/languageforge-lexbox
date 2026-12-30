# A restored word loses its reversal entries at the next sync (03:00 to 04:10)
Nobody had fixed it: #233's own test and description called it a known limit, and lane 2's whole-project check listed it as a known difference.

## What happened
1. A word or meaning is deleted (either side). The sync deletes it in FieldWorks; LibLCM takes it out of SensesRS and leaves the reversal entry empty. FW Lite keeps the id in SenseIds, hidden.
2. Restore in FW Lite: there the link shows again at once.
3. Next sync: the sense is created in FieldWorks with its old id, without links. Then the one-way reversal sync makes FW Lite equal to FieldWorks and removes the link there. Both sides have lost it for good.

## Table (real sync, real FieldWorks project; each for a word and a meaning, entry shared with another word or not)
| Deleted in | Sync between | Restored in | Before the fix | Now |
|---|---|---|---|---|
| Lite | yes | Lite | lost on both sides | back, same place |
| FieldWorks | yes | Lite | lost on both sides | back |
| Lite | yes | FieldWorks (brought back with its links) | fine | fine |
| FieldWorks | yes | FieldWorks (same) | fine | fine |
| Lite | no | Lite | fine | fine |
| FieldWorks | no | FieldWorks (LibLCM's undo) | fine | fine |
Deleted on one side and restored on the other without a sync can't happen: the other side still has it.
LibLCM's undo of a delete puts every link back in its place. That was the model.

Reversal entry edited meanwhile: before the sync that deletes in FieldWorks, its edits count (new link back, removed link not, order too). After it: a rename or move of the entry keeps the link, a deleted entry stays deleted, other senses keep their places.

## Fix (claude/reversal-2-sync, 12471394a to 073a48b3e, #233), new class ReversalLinks
- A sense in the CRDT that FwData didn't have at the start of the sync: link it in FwData to the entries that the CRDT has for it. Only adds.
- A sense in FwData that the CRDT doesn't have: note its links before it is deleted there and bring the CRDT's hidden links in line, with the existing Add/RemoveReversalSenseChange.
- No new change type, no stored field.
Rejected: taking what the CRDT has for all senses (would undo unlinking in FieldWorks; one planted bug does this and a test fails), a two-way sync (far bigger, needs a merge rule for every field).

## Combined branch
claude/lab-restore-reversal-on-everything (4ea776e9a, on claude/lab-batch23-b 0be9e8a7f). Conflicts: SyncInternal and fwheadless-merge.md. `new ReversalLinks(...)` must come BEFORE mergeSync.RepeatInFwData, and Restore takes merged.Crdt. The tests there use EntryRestoreService. 55 reversal tests and 161 merge and restore tests pass.
claude/lab-whole-project-restored-links (5f1794014) = that + claude/lab-whole-project-check with the two known losses taken out of the expectations. All other differences of Sena 3 stay as they were: 5 of 5.
Undoing combined meanings after a sync: the meaning that comes back has its reversal entry again; the other one keeps the link too, as before.

## Not done
- Nobody but the author read it. It writes to FwData, so it needs an independent reader.
- #310 (screen) has to merge #233 forward.
- An index that can't be read at the moment of the restore: links not written, lost once it is readable. Reasoned, not tested.
- Links that were lost before this fix can't be found again by it.
- FieldWorks itself, FwHeadless with Mercurial, a real Lexbox: not tested. "Restored in FieldWorks after a sync" is simulated by making the objects again with their links.
