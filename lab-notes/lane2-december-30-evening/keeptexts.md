start Wed Dec 30 17:38:23 UTC 2026
#389 review: 6 plants, 5 caught; "Lite's own merge not repeated in FieldWorks when off" was not -> test added. No fault. Stopped sync on->off, undo, Lite merges/moves into the source: nothing lost, the source word stays.
liblcm joins note, citation, literal with a space, gloss/def with "; ", fills empty ones, leaves equal ones.
Task 2 built: MergeSync.WithWhatLiteChangedInMerged, a02844c07 on claude/keep-typed-texts-in-merges. Baseline loses 45 of 65 text cases and 9 of 12 meaning cases, now 0. Random 75 histories no text lost; seed 11 history 4 = known unreachable state (killed before snapshot + undo).
Lab: /home/user/wt/kth-new (claude/lab-merges-batch27), harness /tmp/run/kth.
#391 draft (keep-typed-texts, on #389). Lab claude/lab-merges-batch27 38bd00c6a, CI 52821125825. Worktrees keeptexts, kth-new. Simulator tests are now SyncChecks/Simulator/SyncChecks.Simulator.csproj.
Opposite merges on both sides with the setting off: text twice ("a; b a"), also in #389 alone.
Simulator: 21 passed, stopped before the end (time).
