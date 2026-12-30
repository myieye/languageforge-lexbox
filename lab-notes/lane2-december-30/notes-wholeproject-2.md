# Whole-project check, part 2 (notes)
Started 22:56 UTC. liblcm decompiled (ilspycmd) in scratchpad/ilspy
## Part 1: PR 319, worktree /home/user/wt/msareview
Risk list (written after the diff had already shown its test): A two words name info that no sense uses -> liblcm repoints the first, deletes the info, the rest lose it; B a word whose sense is not one that uses its info; C combining two meanings deletes the info of one, words without a sense lose it (also when the kept one takes the other's part of speech); D DerivStep.EqualsMsa throws; E move/delete of a meaning (#111 has the move; FLEx's own delete clears it)
PART 1 DONE (23:10): PR 319 now c1cb9e549. A, B, C were real, fixed + tests + 5 plants. D only from LIFT imports, liblcm itself throws; sync falls back. E: #111 covers moves.
## Part 2 (worktree /home/user/wt/wholeproject)
- Scenario.Differences: exact expected differences with reasons, each must be there. Control is now made after the FLEx edit
- IsProtected on renames: harness fault. Old migrations wrote val="true", liblcm writes "True". Comparison reads booleans now
- Font Charis SIL: known choice, CreateWritingSystem in FwDataMiniLcmApi ignores the font on purpose (comment there + test IgnoresFont); value = liblcm default
- run: /tmp/run/wp2-run.sh <log> <filter> (BUILD=1 builds first); show one test: python3 wp2-show.py <log> <name>
- To check: HomographNumber after merging (FLEx renumbers, ours?) in MeaningsWithAnalysesWithoutSense_Merged(false)
- 23:42 WordsAndMeanings, SemanticDomain, renames, merges, links pass with exact differences (Footprint/WholeProjectTests.cs). New file WholeProjectMoreTests.cs: restore, undo of combined meanings, deleted publications/types, writing systems, recordings, notebook. Run r3 = everything left (wp2-r3.log)
- 00:06 (Dec 30) ALL ~20 red ones + new scenarios pass with exact differences; UnseenIn removed (last 4 vague ones made exact, needs a run). Random seeds 4,5,6,7,10 x 4 rounds clean
- Limits found, not faults to fix here: undo of combined meanings after a sync leaves words in texts + reversal entries with the other meaning (FLEx joined them, own test); restoring a deleted word loses its reversal entries at the next sync (FwLite only reads those); DeleteComplexFormType also deletes types FLEx protects, unlike variant types, but no screen offers it
- LESSON: don't hold both dn slots with long runs, own build starved 10 min
- 00:17 all exact now, pushed; 3 bugs planted in one build, all 3 scenarios caught them. Random run 2 (seeds 3,12-18): wp2-rand2.log
- 00:32 random: seeds 4-12, 14-17 clean (13, 18: see wp2-rand2.log), seed 3 red only for the known order of meanings when FLEx makes a subsense while Lite reorders (T.md line 631); left red. Lab head 6e0c74c85
- CI for #319 started by hand: run 52644300828 (queued)
- Left: Scripture links (none in Sena 3), PR 430, whole WholeProject set in one run at the final commit (each passed in one of r3-r6/all1)
