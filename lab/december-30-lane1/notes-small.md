# notes-small: started Wed Dec 30 07:28:20 UTC 2026, worktree /home/user/wt/small

- 07:4x: read liblcm source by raw URL (task asked). One gh code search on sillsdev/FieldWorks went out before I noticed the brief limits GitHub to the two forks; not used further, FieldWorks source not read by me.
- 6: already fixed (43b3c9b46/af72bb0dc on #316, in lab branch), Playwright test exists; will run it.
- 7: fixed by #322, which is in the lab branch (flex-wrap). 4: restore never undoes a merge (reads only VersionRestoreService); checking the note
- 1: fixed on local branch small308 (for claude/subsenses-read-only): next siblings stay under the parent. C# + TS tests failed first.
- 3: STOPPED by the coordinator, lane 2 builds it (claude/say-merge-refused). Never pushed. Unfinished work: /tmp/run/small-refused-merges.patch (backend with tests that failed first, viewer test only, no viewer or lexbox text).
- 5: LEFT. A top level sense gets no SetSenseParentChange in the filling sync, so a later real move in FieldWorks is also "first change, null to value". "First commit with parents in the project" would hide the first real move in a project without subsenses. The change itself doesn't say which it is.
- 1 pushed: claude/subsenses-read-only e3d137f4d, merged in claude/lab-small-faults.
- 2: the block in the Classic view removed (existed only on the combined branch). LibLCM's MorphTypeRA setter only renumbers homographs, no check. Docs say what to do with the allomorphs. Playwright test failed first.
- 4: the note already stands beside "Undo merge" in History; it didn't name list items. Restore/undo of a version never undoes a merge, so they need none.
- 6: test on lab branch passes. 7: measured at 1100, 1300, 1500 px: not cut off.
- END: lab head 871dfe6ed. 1807 unit tests, svelte-check, eslint pass; no CI. #308 got 4ecc45c59 since (rename), not merged here. #308's description still lists the reorder limit.
- FINAL: claude/lab-small-faults is final at 56de90895 (pushed), ready for claude/lab-batch25. This replaces the END line and point 2 above.
  Point 2 reverted: the Classic block, its test and texts are as in lab-batch25-lane1. Docs (allomorphs.md) name the limit in the Lite view and downloaded projects.
  Has #308 at 4ecc45c59 (SetParentChange:Sense). Resolved here: sena-3 project (8 changes and the model version list, nothing else), snapshots, ChangeType.ts, labels, SyncChecks' known failure (built, not run). claude/lab-formats-2 may resolve the same rename: expect a conflict in the sqlite file.
  Tests: LcmCrdt 714, sync 52 with sena-3, viewer 181 of the touched folders, svelte-check, eslint of the touched folders. No CI.
  #308's description is updated.
