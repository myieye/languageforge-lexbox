# reader-308, second reader of 1d306e67c. Worktree /root/wt/reader308, claude/lab-reader-308 from f9eaeae74

## Risk list, written from the code (before reading the author's description/tests in detail)

1. What is under a reparented sense is "moved" too: a(x,y),b -> b(a(x,y)) writes places for a, x AND y. Lite's own swap of x,y would be lost; without the fix only b was written. => can be WORSE
2. First sync after an upgrade: snapshot has no parents, so EVERY subsense counts as moved (light). a(x,y,z),b,c -> b,c,a(x,y,z): now a,x,y,z written instead of b,c. Lite's order of x,y,z lost. => can be WORSE
3. Second diff (Lite -> FieldWorks): parents in the CRDT are still the old ones there (copied last), so what FW just reparented counts as moved again; is the result the same order, does it write to more senses in FW?
4. before.ToDictionary throws on a repeated id, the old way didn't.
5. moved nonempty switches the whole entry to another algorithm; ties fall differently.
6. viewer's updateEntry path uses the same SensesSync; a client that leaves out parents.
7. Merges (MergeSync transforms the before list), restored senses, moves between words: parents in the before list may be of a merged/deleted sense.
8. Sense moved to another word: Add, no weight. Its new siblings?
9. Examples/pictures/components: moved=null -> same as before by reading.

## Found (scratch: FwLiteProjectSync.Tests/Scratch308Tests.cs, not committed there; /tmp/run/r308 results)

- Risk 1 PROVEN: a(b,c),d ; FW puts a under d; Lite swaps b,c => swap lost with the fix, kept without. Also a(b(c(d,e))): b or c moved out. Worse than without the fix in 4 of 400 random single pairs, together and later timing.
- Cause deeper: the first diff should only compare senses that have the same parent; ReorderSenses puts the flat list right afterwards. New rule: siblings compared among themselves, a sense with another parent is placed like a new one, what is under it isn't touched.
  First version: old 14, 1d306e67c 7, new 4 faults of 400. It also fixes the known rest "new last subsense can land first".
- Batch 1 (12 x 400 random histories, old = no fix, author = 1d306e67c): new rule better or equal everywhere vs author, except: a FieldWorks merge of a parent into ITS parent (Lite's swap of the subsenses lost) and tie by size. Both being fixed: parent that is gone -> judged from the flat order.
- Projects without subsenses: same number of changes in all three; to check file by file.
- Left, by design: Lite's offline swap inside a sense that FieldWorks moved, arriving AFTER the sync, is overwritten (one position per sense; either the subsenses or the other senses have to be written). About 1-2 of 400, no-fix version kept those but lost 7-9 others.
- Left: two things put in the same gap (a new/placed one from each side): either order. Not a loss.
- Coordinator: at the end merge origin/claude/lab-batch31 (f1b4dfba8) into claude/lab-reader-308, run sync tests again; NO CI on lab branches.
- Final rule, 7,200 random histories (16 lists): faults old 335, 1d306e67c 219, new 218 (batch2.log; 6,800 histories, 338 and 235 for the others). The rest "new last subsense" is fixed. Vs 1d306e67c worse in 4 of 7,200, all "both sides put something in the same place" (either order right). Vs no fix also: Lite's offline swap inside a moved sense that arrives after the sync.
- Lab: 633 sync tests pass before the merge of batch 31; #308: 248 + 54 + 22.
- The author's table was a coin toss for a,b,c(d) + d out to 3 / a to 2 with a late edit (two get the same position, ids decide). Now left out only when positions are shared and the edit is late.
- Final heads: #308 9e098e6c7, lab e1da1ff2f (with claude/lab-batch31 at 999a6750c). 851 sync tests pass there. 7 bugs planted, all noticed, one only after a test was added. No CI started.
