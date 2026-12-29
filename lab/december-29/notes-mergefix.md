# mergefix notes; start 11:22 UTC Dec 29
- 11:50 UTC. Tests for findings 1-3 written, failed on real code: rows B-then-C for chains in B/C, row C-then-B for a1 into c1 + A into B; variant type undo. Opposite order passes as the review said.
- Wider table: LcmCrdt.Tests/Merging/ChainTable.cs (lab, needs InternalsVisibleTo LcmCrdt.Tests in SIL.Harmony.csproj), run by /tmp/run/mf-table.sh OPS DEL UNDO SEEDS OUT. Real reactions, replay in memory: 1 million histories in 5 min.
- Old code: 20 lost meanings in 21k (2 ops, 2 deletes), 2244 in 995k (3 ops). Suggested fixes: finding 1's fix itself caused a new loss ([a>b B>C b>c xC xA] knows 1: a sent home too early while b's word was on its way back). Mine: the undo tries a second time after the entry came back, then looks inside.
- Left: a meaning that an undo put back into a word, that somebody who hasn't seen the undo deletes = same as a new meaning in a deleted word (exists on develop). Known limit.
- 12:19 UTC pushed 1403d222d to claude/merge-dynamic (fixes 1-3 + MergeChainTests, 21052 histories in ~10 s; lab with 1.48M histories, 8 id orders, 3 deletes, undo after: 0 lost). CI dispatched. Next: merge up (293, 298), then part 2.
- 12:26 merged up: 252f7a8e6 #293, 1973d9a7d base, c7734030f #298; CI dispatched for 288/293/298. Lab 3 ops: 2M histories, only the known class left. Part 2 starts, worktree /home/user/wt/merge-all, claude/lab-merge-fixes-on-everything
## Part 2: own risk list for d428267ad (before reading its tests)
R1 same pair merged by two people: second record hides the first; the undo then keeps the chosen text. (likely)
R2 undone by two people: second undo's edits are applied by screen text, maybe to the wrong form. (likely)
R3 A merged, B deleted (A back by reaction), B restored, A merged again: stale record.
R4 merge whose target form is uncertain. R5 undo not applied because of another merge. R6 morph type. R7 two edits of one path. R8 swap before/after merge/undo in every order. R9 cleared text. R10 FieldWorks edited the former form itself.
- 12:42 Part 2. d428267ad: undoing it fails 6 of its tests and the random one. Two new faults in it, tests failed first, fixed in CrdtMergeApi.GetAppliedMergesInto: (1) two devices undo the same merge after a swap: the former form got the text of the new one in FieldWorks (loss); (2) two devices make the same merge: the undo left the chosen text. Mutations by hand running: /tmp/run/mf-mut-swap.txt.
- Suspicion on notes (#302 + merge) is REAL; not visible on #302 alone (no merges there). Fixed on the lab branch in VersionRestoreService.KeepTextsOfMerged; lab branch now has lab-restore-version-on-everything merged. "Restore this version" stays exact on purpose.
- Lab branch head 79ac67060.
- 13:04 CI green at 1403d222d (52519084756) and 252f7a8e6 (52520377669); 298 c7734030f run 52520381140 still running. Devin at 1403d222d: 1 severe, new and right: a meaning that Ben deleted himself, with both words, comes back (the look inside ignores IsDeletedToo). Fixing on #288, then merging up again. 1 non-severe: "Unspecified" beside a type added offline before the undo -> known limit.
- lab-batch19 has a test (AfterAMerge_WhatItJoinedIsShownAsGoingAway..., row undo) that expects the opposite of the coordinator's wish for notes: I merge lab-batch19 into the lab branch and change that row.
- 13:33 coordinator: take lab-msa-in-merge into #288 (read it: no fault found) and merge up; lab-msa-on-everything into my lab branch, everything side wins in MorphoSyntaxExtensions.cs. My lab head becomes batch 19.
- 13:45 END. lab head bff63c723 for batch 19; #288 6271fb140, #293 a2157473a, #298 a2ced5211; CI started, not awaited. PR texts done.
