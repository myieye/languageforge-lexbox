# unexplained2, started 12:18 UTC

- cause 1 (12:35, reading): CRDT list is unique everywhere (Create Distinct, Add checks, patch refused). liblcm's ILexSense.MergeObject replaces the source by the target in SensesRS, so an entry with both has the target twice; bridge reader hides it by Distinct. Undo adds the source back, double stays. Plan: LexEntryMerge drops the source's link first
- 2 (12:50): CI failure (job 163908628355) = 8-9 rows read before the new word, 10 (test's max) after; nothing missing. virtua leaves out its buffer until it has measured one screen of rows ($isEstimating in core getRange); skeleton rows measured + 40 px guesses => 8 rows, buffer follows after the next measurement. claude/everything has itemSize={ROW_PX} (a1fc9155d), so no estimating there: 16 of 16 pass here. develop hasn't. Checking on develop (/root/wt/ux2-dev, port 5872)
- 2 traced on develop, WebKit: 9 rows at first (visible down to 424 of 584 px, scroll height 58,938), then 12, then 13 (scroll height 126,050). So a short empty bottom third while loading; the new word itself is never missing. Fix = itemSize for develop (only in the combined branch so far, no PR has it): branch claude/list-draws-its-buffer
- FAQ: true, same rule (restore writes the link again after the older removal). Worktree /root/wt/ux2-144 (branch ux2-144 = #144): text + test LinkRemovedOfflineBeforeTheRestore_IsBack
- 2: with the fix 16 of 16 (WebKit, develop), before 2 of 8 red. 13:0x: lab branch merged with lab-mixed-builds-32 (whole-project check). Waiting for .NET slots
- 12:50 DONE: #418 claude/list-draws-its-buffer cf751b56d (develop). #144 848079552 (FAQ + test). Text of #144's description not touched
- Waiting for a slot: /tmp/run/ux2-t1.log = test in /root/wt/ux2-256 without the fix (AReversalEntryOfBothSenses, PROBE to be removed). Then fix in LexEntryMerge.CombineSenses, push to claude/merge-3-fieldworks-sync, merge into claude/lab-unexplained-2, run WholeProjectReversalLinkTests there (its control already changed, uncommitted)
- 1 proven red without the fix: {target, other, target}. PROBE: liblcm does the same to ComponentLexemes/PrimaryLexemes of a complex form that has both merged words or meanings as components (2 each instead of 1), and to relations (known, accepted in Relations_StayWithTheOtherWord). Checking what Lite reads there
- 13:55 (CET): fix for reversal entries AND components of a complex form in LexEntryMerge (ux2-256): 103 MergeEntriesTests pass. ux2-steps3.sh runs the sync test AComplexFormOfBothWords without, then with the fix, + all MergeSync tests
- 14:05: #256 is superseded; the code lives in #288 claude/merge-dynamic. Moving the fix there: /root/wt/ux2-288 (branch ux2-288). ux2-256 isn't pushed
- 13:15: #288 pushed (189 merge sync + 122 bridge tests pass); lab merged; running CombinedMeanings whole-project tests -> /tmp/run/ux2-wp.log
- lab merged, conflict with #319 in LexEntryMerge resolved by hand (Merge + CombineSenses): whoever merges #288 into the combined branch meets it too

## FINAL 13:15

- Whole-project check on the lab: the entry that had both meanings is exact again after the undo. Still red, both for the asked-for exception only: three entries that had only the merged meaning keep the other one too. The exception's wording now covers all that is left. No expectation touched; only the control now drops the link liblcm doubles
- Not fixed: relations of both words/meanings also get doubles from liblcm (known, a test on #288 accepts it); merges made in FieldWorks itself
- CI: #288 52970265971, #144 52966655122 (UI 52966655231 green), #418 52967488982 (UI 52967489094 green)
