# Third read of #385, and the rest of the both-sides table (December 30, 20:22 to 22:30 UTC)

## My risk list, before reading tests or description
1. Who deleted: author name of the commit; old commits without it count as FW Lite (then nothing is rescued, as today).
2. Deletes counted in the time something was in its parent; parent deleted before it arrived; deletes that were undone.
3. The server stops between the sense and its links: the sense is alive again, so its links are never looked for. **Real, fixed.**
4. What comes back is the text of the last sync: FW Lite's edits are lost, and a picture or domain that FW Lite removed comes back. **Real, fixed.**
5. Old place gone and FieldWorks moved the sense: the sync creates it with every example FieldWorks has, also those FW Lite deleted. **Real, fixed.**
6. Same, with examples that FW Lite moved elsewhere: Harmony ignores a create of something alive. Fine, tested now.
7. An example that FW Lite had moved INTO the lost sense went back to its older place. **Fixed.**
8. Examples that FW Lite added to the sense were lost. **Fixed.** One that FieldWorks deleted must not come back that way: tested.
9. Subsenses, variant links, reversal entries, custom texts (combined branch only). Variant links were lost. **Fixed there.** The others are fine, tested.
10. A cycle in the recursion over parents: not possible, the parent of a subsense is not a parent in the CRDT.
11. A second offline device deleted the sense before the rescue, and sends that after it: the rescue wins. NOT fixed. The delete can't be told from one that was meant to be undone without storing something new. The person sees the sense again and can delete it.
12. In the same way: an edit from before the rescue that arrives after it is lost.
13. Old place gone and FieldWorks moved the sense: FieldWorks' version comes back, without FW Lite's other edits. Needs three rare things at once, left.

## New timings in the check with both sides on one word
AfterARestart (the server can't send, restarts, then both edit), AfterARolledBackCommit (Chorus finds a broken file, undoes its commit and puts the server's project back), AfterARolledBackMerge (chorusmerge fails while it merges the FieldWorks edits). On claude/lab-late-on-batch28.
Needs python 3.12 or older first in PATH. With \) at the end of the DisplayName filter, because DuringTheSync is also in FwLiteDuringTheSync.
Copies of the build output run side by side; BrokenTool renames a file next to the test, so each run needs its own copy.
Start dotnet builds under flock with the lock's file descriptor closed for the build, or the build servers keep the lock.

## Results of job 2 (each pair of edits on a word of its own, real Send/Receive)
"All" is about 2,420 pairs. Compared with compare-findings.py, which compares two runs case by case.
- AfterARestart, all four quarters: 114 pairs with a finding. The same pairs in BeforeTheSync (build of claude/lab-batch28) give the same in 113. The other one, a new first picture beside a removed one, landed second; with claude/lab-batch28 it is right.
- AfterARolledBackCommit, all pairs with a picture or recording, and a quarter of all: the same as BeforeTheSync.
- AfterARolledBackMerge, all pairs with a picture or recording, and a quarter of all: the same as WhileAMergeWaits in 96 of 99 and 98 of 100 pairs with a finding. In the other 5, Chorus doubled a meaning that one moved and the other edited, and kept the other copy.
- FwLiteDuringTheSync and FwLiteWhileAMergeWaits, pairs with a move, delete or merge, with #385 at 384cf7c9d: nothing gone that nobody deleted.
- In none of these: a failed sync, sides that differ, a new device or a replay that differs, or a sync that doesn't settle.
- Control with two FieldWorks users for the quarter of AfterARolledBackMerge: same in 83 of 100. Some of the others have no control: "sense-to-other-word" exists only for FW Lite, so OnlyFlexXFirst leaves those pairs out. An edit in FieldWorks beside such a move doubles the meaning. The nearest FieldWorks edit, sense-to-new-word, doubles for two FieldWorks users too.
- Not run: the other three quarters of the two rollback timings; WhileAMergeWaits, AfterTheSync and AfterAnotherFlexUser in full.
- Still landing in an unexpected order (for lane 1): FieldWorks moves a subsense to another meaning or swaps subsenses while FW Lite moves a meaning first or last.

## Planted bugs
Noticed: who deleted it, deletes after it had left, undone deletes, own deletes of added examples, links of complex forms and of variants, what FW Lite deleted, text of the last sync instead of ours, order beside neighbours, order of examples.
Not noticed, because the result is the same: what FieldWorks deleted meanwhile is created for a moment and then deleted again (two places).

Speed of the lookup, 4,000 words: 20 to 80 ms with nothing gone, 0.3 s with 1,600 words deleted in FW Lite, 1.1 to 1.6 s with 501 meanings to bring back.
