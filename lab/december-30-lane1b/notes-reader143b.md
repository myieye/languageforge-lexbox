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
