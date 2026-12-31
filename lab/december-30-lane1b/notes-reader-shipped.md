# notes-reader-shipped (Thu Dec 31 02:17:45 UTC 2026)
- Q2: seed 4 traced: server merged c61 at t1, Lexbox down; Lite typed c65 at t2 not seeing it. Newest wins in Harmony, and FieldWorks hasn't changed since the snapshot -> Lite wins by both rules. Better patch than the proposal, uncommitted: only texts that merge has READ are excused (IsOnlyInAMerge), not later ones.
- Q3: temp test RestoredPartsRepairTests (72 cases: 4 parts x 18 events) on lab branch: all equal, 0/0. One real fault: link + entry deleted and restored twice = link lost (GetLostLinks IsAfterDelete looks at last deletion only). To fix on #143 (worktree /home/user/wt/r143, branch reader-143).
- Q3 perf fault (real): every restored entry in which a meaning with an example is deleted later costs 236 ms (8k entries; ~1 s in large) in EVERY FwHeadless sync, forever. Fixed in r143 by RemoveThoseInDeletedOnes (uncommitted). TmpManyRestoredTests.cs is temporary, never commit. On lab, merged ones must not count as gone.
- Tests in lab changed (uncommitted): comments checked when off, B() both ways, KilledMerge full with the variable.
- CI FwLiteProjectSync job of 52882436146 green 2315/2 skipped: swap/tree fixtures done off.
- 03:05 #143 fix committed on reader-143 (not pushed until plants ran, /tmp/run/rs-plant.out). batch helper merged db9f50fca up into 144/302/380 already at 02:37. Pairs on CI fail: first sync fails, suspect 30s x3 upload timeout
- 03:08 merged up locally: worktree r325, branches r-144 r-302 r-380 r-231 reader-325; tests by /tmp/run/rs-up.sh -> rs-up.out; push after green. Lab merge d7e87beff in shipped, not built yet. CI faults/checks/sync green, simulator red only by seed 4.
- 03:19 pairs CI failure = test hub's 30 MB limit (fixed, LexboxHub). Recovery seed 105 off red: c47, c48. New CI dispatched on both branches.
- 03:42 pushed 143/144/302/380 and lab d61d6696a; new CI runs. LateMoveSyncTests has a TEMPORARY 'where true' in shipped: revert. 231/325 tests running (rs-up.out)
FINAL 04:00 UTC. lab-shipped-setting c93dded4a pushed, lab-shipped-seeds e7b2f9b34. Up: 143 ad2cf7b9c, 144 9ce6c407f, 302 e2321ef10, 380 be928e9d9, 231 871bf1b3d, 325 80b22bfa6, all pushed, targeted tests green.
CI to read: 52896895725 (setting), 52896897812 (seeds and all pairs). Open: all pairs off never finished yet.
Full history replay (SYNC_CHECKS_FULL_HISTORY, only by hand): up to 20 pairs merge words; backwards can be red with the setting off, use SYNC_CHECKS_REPEAT_MERGES=1.
Limit in docs: undo of a merge on a device that lacks FieldWorks' newer text replaces it (both settings, seed 105, test ATextFromFieldWorks_StaysWhenAMergeIsUndone_IfLiteHadIt).
