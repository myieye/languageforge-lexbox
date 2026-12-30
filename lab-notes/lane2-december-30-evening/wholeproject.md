# wholeproject
- Part 2: lane 1 already merged #111 (cdf08810f) into #288 at 584afe219; nothing pushed by me.
- Baseline (527cf1e08 = lab-whole-project-check + everything 5f0d5495a): 16 of 37 passed, none failed, then stopped: machine too loaded.
- Finding: CombinedMeanings_UndoneAfterTheSync: the meaning gets its reversal links back, but the other meaning keeps those it got from the merge (all entries, also ones it never had). 5f1794014 expects exactly that ("new LexSense <other>"), so it is wrong there. The three Word_Restored cases are right: every link once, old order.
- The WholeProject filter has 71 tests at faa45e4d9 (60 old, 11 new): 69 pass over several runs, 2 red for the finding above. Shared machine: 3 to 5 min a test under load; the whole set didn't fit in 40 min.
- #288 f82a28fc4: 198 bridge and 180 MergeSync tests pass.
