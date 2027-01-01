# window41
- Worktrees: wt/window41 (from lab-second-window-save), wt/window41-merged (claude/lab-new-in-merged from lab-batch40).
- Save fault: found in release 2, which lacks #408. everything has the lock; the lab test nests dispose in the edit on one thread and bypasses the lock, no app path does that. Make it a two-thread test.
- New in merged: before the sync of the merge all kept (MergesKeepWhatLiteTyped); arriving after it lost (LateCommits). Plan: remember FieldWorks's merges in local state, take late parts along before first diff.
- Done 16:56 UTC: lab-second-window-save 77c7d8542, lab-new-in-merged 1d9f566bf, lab-release2-window41 (#408 + the cure, on release 2). No CI, no pull request opened or changed.
- Run only one test process per worktree: two share FwLiteSyncFixture and delete each other's folder (17 + 3 false failures).
- Joining after a failed save: not reproduced (about 350 timed tries in the demo, both viewers); mergeEdit never joins texts.
- Open: comments stay with the merged word; late spelling or part of speech in a merged word; merges synced before this version; speed with a large project not measured.
