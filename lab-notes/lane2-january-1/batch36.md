# batch36
- Job 1: branch claude/lab-batch36-lane2 a78e89b32 pushed (wt /home/user/wt/b36). One conflict: merge-words.test.ts (both kept). CI: FwLite 53075534233, API 53075536253, Harmony 53075538084, everything 53075539966. Added files: 4, no whole-project check.
- Job 2 leads: (a) text that arrives between what the user saw and the save is named as seen (CrdtMergeApi.MergeEntries reads seen commits at save); (b) left-out text through a chain A->B->C may come back; (c) TakenAlong = "true" doesn't say which word.
- t1: 434 tests of merging/stored formats/late work/restore pass in b36 (t1.log). Attack tests in LateWorkOnMergedTests.cs of b36 (uncommitted, // ATTACK), a1.log
- Attack results: weight 5,000 edits = 195 kB (159 kB gz), merge 62-235 ms, not cumulative over repeats. TWO REAL FAULTS, not of the format: (a) proven, text hidden for good -> cure on #288 CrdtMergeApi.MergeEntries (leave out commits that changed a field that isn't as the user saw it); (b) proven, left-out text comes back after A->B->C -> cure on #407 FindTakenOut over the chain; (c) TakenAlong -> id of the merged one, #407.
- Worktrees s288 (claude/merge-dynamic), s407 (detached at late-edits-of-merged; push HEAD:)
- Cure (a) in s288, 198 tests pass (uncommitted until point 2). NEW from coordinator: tool-results/formats.md points 2 (Included all levels, BOTH halves), 3 (late link lost by undo), 4 (TakenAlong id). Fix in one go on #288/#407.
- Point 2 proven with 4 failing tests in MergeChangesTests (s2.log); implementing both halves in s288
- Point 2 committed in s288 (217 merging tests pass, with both halves). Now trying point 3 there
- 04:01 s288 pushed, three commits 4581e338b e7f4fe555 3a120c6ca : arrived-since, all levels, late link. 497 tests. Next: s407 chain + TakenAlong id, then merge 288->298-base->298->407->lab b36
