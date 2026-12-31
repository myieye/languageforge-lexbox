# Reader of the last fixes on #143 (started 03:59 UTC, Dec 31)
Worktree /home/user/wt/r143b, branch claude/lab-reader143b (made it myself, it wasn't there).
## My own risks, written before reading the author's notes
1. A late delete or move of the part sorts before the repair, so the repair undoes it. The same holds for RestoreEntry itself (a sense that somebody deleted meanwhile).
   Every restore/repair only revives parts that nobody deleted, so "delete, then a restore commit brings it back" always means: the restore didn't know. Detectable from history alone.
2. The repair writes again and again: a link that is dropped again (loop, same link twice).
3. A dropped equal/looping link in a restored word is a candidate for good: full history load in every sync.
4. GetChanges for everything ever deleted, in every sync, once one word was restored.
5. A part comes back that went for a reason without a delete change (loop link whose other link was removed later).
6. Counts, dry run, kill between repair and merge, author shown for the commit.
- 04:20 Table (temp test TmpHistories in worktree r143b-pr, never commit; results r143b-h*.txt, summary r143b-sum.py): the repair cures 141 of 612 histories in which no app repairs, makes 2 worse (a new meaning deleted late), all else equal. The big limit is the restore by hand (a meaning deleted meanwhile is back: 61 of 118), the same with or without the repair. Rule "delete again what a restore undid without knowing" gives 0 back, but it is an automatic delete, declined earlier; undo in #302 may write the same marker.
- Cost FAULT: restored words with a link added twice, a loop, a meaning/example/link end moved out and deleted then are looked into in EVERY sync: 20 words = 3.5 s with only 1,500 words. Fixing in GetEntryIdsWithLostParts (last state counts; links that can't come back).
- 04:46 #143 c62bd8bdb pushed (cost fix, test red before with 6 words too many). 3 plants, all noticed (r143b-plant.out). Up branches r143b-144/302/231/380/325 in worktree r143b-up, FAQ sentence on 144.
- Random (temp TmpRandom): 67 histories on #143, 831 looks, 79 repairs, full look finds nothing more. Lab with merges and variants: 119 histories, 1546 looks: 4 more found: 1 old gap (a late link names a word that was merged into the restored one: seed 44, also before my change), 2 links that were a loop when added (stay away as in a word nobody deleted), 1 useless.
- DONE 05:06. Pushed: 143 c62bd8bdb, 144 96fbe1748 (+FAQ), 302 22e8884c9, 380 122d845fb, 231 44672636c, 325 127e90b39, lab-reader143b 2047cde6d (merge by hand: variants, merges). Body of 143 updated. Temp tests kept in /tmp/run/r143b-tests (tmpmode switch: r143b-tmpmode.patch).
- 8,000 words, 2,400 restored, 173,221 changes: 0.7 s per sync when nothing is to be repaired (0 before db9f50fca). Residues at that size not measured, only at 1,500 words.
- Open: lab-batch31 has shipped-setting without this; lab gap seed 44; declined rule (delete again).
