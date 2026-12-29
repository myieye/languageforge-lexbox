# Notes: refs (missing references). Started Dec 29 03:15 UTC
Worktrees: /home/user/wt/refs (claude/missing-references on rebuild-first), refs-dyn (detached homograph-dynamic ddad56c6e), refs-ev (detached everything b619cbe74)
Lab: /home/user/wt/refs FwLiteProjectSync.Tests/ReferencesLab.cs + Entry.LabRefs switch (uncommitted!), results /tmp/run/refs-sena.txt, refs-large.txt (run by /tmp/run/refs-lab.sh)
Findings so far (sena-3): the FW sync removes every stale link itself (snapshot has it, fwdata not): same 300 changes with/without references. Only a link added AND deleted between two syncs stays, and blocks every sync; #119 cures that without changing replay; references cure it too (rebuild takes 50 of 50 out, sync then ok). Live sena-3: rebuild with/without references gives same tables; +59 KB.
Verdict leaning: not worth it in #257 (version 4 rebuilds all anyway); #119 in release 1 instead.
Test written: LcmCrdt.Tests/ReferencesTests.cs (reflection)
refs-dyn has uncommitted: ReferencesTests.cs, ReferencesLab.cs (+ recreated case), #119's tests merged in SyncTests.cs -> all 8 pass WITHOUT #119's code: on version 4 its code isn't needed, on #257 it is.
ReferencesTests on dyn: no fault, only needs list lines for merge fields (Merged.*, FromMerged, MergedHere, FollowedSenseFrom, VariantOf, Variants).
KEY NUMBERS (20,000 entries, one publication deleted in Lite; /tmp/run/refs-large.txt = #257, refs-dyn.txt = homograph-dynamic):
 #257 without references: delete 0.05 s, 1 snapshot. #257 WITH references: 90 s (busy machine), 20,001 snapshots, +18 MB. Dynamic line: 4.3 s, +20 MB (its Harmony preloads the cascade). => strong reason against #257.
 Dynamic: next FW sync writes 20,000 no-op RemovePublication, 84 s, +34 MB; second sync 0/0. Old apps need those changes to lose their copy.
 Recreate deleted publication under same id in Lite before a sync (no screen does it): FieldWorks then loses it on all 1,462 entries.
Pushed claude/missing-references 1d17de19b (test only: LcmCrdt.Tests/ReferencesTests.cs). Labs moved to /tmp/run/keep/ReferencesLab.cs.txt, TwoAppsReferencesLab.cs.txt, references-lab-switch.diff. Mutations: /tmp/run/refs-mut.txt. Next: PR, CI, Devin, re-measure 90 s, report.
Two apps (#257 rules vs references): all ends alike once the old app updates; concurrent add beside a delete is dropped by both; a publication made again under its id: old app shows it on its words again only if it still had the copy.
04:05: PR text at /tmp/run/refs-pr.md (not yet opened; fill DELETE_OLD/NEW, DEVIN). CI run 52442321339: only Viewer UI job failed (test-only C# change; check).
Side finding: on #257 deleting a part of speech on 20,000 senses takes 89-94 s already (3 runs), dyn line publication 4.3 s. NOT cured by d08dd83e0 (tried, refs-l3.txt). Cause being looked for.
CAUSE FOUND (stacks): the 90 s is the full-text search table, one DELETE per entry (EntrySearchService.InsertOrUpdateEntrySearchRecord), not Harmony. claude/faster-search-table (827f25cb7, in dynamic line and everything) cures it. The commit message of 1d17de19b blames Harmony: wrong, say so in the PR.
PR 299
Devin clean, PR 299 text updated, throwaway worktrees removed. Lists for the other branches: /tmp/run/keep/ReferencesTests.{homograph-dynamic,everything}.cs.txt, 119-tests-on-homograph-dynamic.patch. Waiting for CI attempt 2 of 52442321339.
CI green on attempt 2. DONE.
