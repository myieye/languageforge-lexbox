# window41
- Worktrees: wt/window41 (from lab-second-window-save), wt/window41-merged (claude/lab-new-in-merged from lab-batch40).
- Save fault: found in release 2, which lacks #408. everything has the lock; the lab test nests dispose in the edit on one thread and bypasses the lock, no app path does that. Make it a two-thread test.
- New in merged: before the sync of the merge all kept (MergesKeepWhatLiteTyped); arriving after it lost (LateCommits). Plan: remember FieldWorks's merges in local state, take late parts along before first diff.
