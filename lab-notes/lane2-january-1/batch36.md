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
- s298 has 288 merged into base 8b1df78d3 and #298 f382a79e0 (local, push after tests). b36: the 3 commits cherry-picked + [combined] custom texts in GetSeenCommits uncommitted. s407: e407.py applied (chain, TakenAlong id, tests); running r1 with product code stashed (git stash in s407!) to see the tests fail.
- 03:24 s6: 174 FieldWorks sync tests pass (25 random). b36: 407 part applied by e407.py, uncommitted until tests pass. CI of a78e89b32: FwLite, API, Harmony green. Then: push all, 5 plants, CI on new b36, PR records, remove s288 s298 s407
- 03:31 pr.py written (PL LAB CI407 args), plants.out and b1.sum running. 288,298-base,298,407 pushed; CI 407 53082499280, 298 53082496101
- 04:50 plant 0 (Merge:Sense record not read) was missed; test added (addtest.py) in b36; to be added in s407 after plants. hist part 2/4 running (hist.log, table.md)
- 04:59 large 02d52dd1c merged, lab/large-38 left out. final CI runs in runs.txt; 1,759 small histories: 0 gone because of it
- coordinator: after CI of 00c40e239 is read, ff/merge claude/lab-texts-36 c99882f93 into b36, push, no CI
288 e1dcaac8d52c688770242b1a1b50e23ef7d7d70f base a512d3bf6a5531d91180b5ccbe73dbe51a452c4d 298 186b691d8b86592821ecb94b6e2dba8a81ea7735 407 f56b10aef9995b3c375c5fccfaabf6bf50e9d4a9 (test c09d7a987b09d39a41b1d548e7d26845b3d3156c)
- timing test fixed in b36 (SyncSpeedTests), texts-36 ff'd, e1dcaac8d picked; push when CI of 00c40e239 read
- FINAL: b36 89d14e9fb pushed, CI of 00c40e239 read, worktrees s288 s298 s407 removed. Open: 46e485141 on #288 (reader40) has to come up
