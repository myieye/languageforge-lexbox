# reader-r2 (January 1, 12:01 to 13:20 UTC), stopped at the token limit
- claude/lab-release2-together at 693aae47f. CI: Fork FwLite 53143045452, Fork API 53143047919. Page: lab-notes/release2/contents.md.
- Took in #385 (1b1a1116a) and the citation forms (#288, #298, #389, #391, #407). #308 stays out.
- Scripts in /tmp/run/r2: jl.py (only JOIN, DEL, LOST of compare.py), onlyhead.py REGEX (product lines that only release 2 has), dups.py (lines doubled by a merge), drop.py, inhead.py (is a joining commit here?), names.py and gone.txt (missing tests), sim.sh NAME FILTER.
- Simulator: worktree /home/user/wt/reader-r2-sim has SyncChecks of 9b1c1a336 fitted to release 2 (RandomMergeRecoveryTests left out, hg set to python3.12). Not committed. It lacks the citation form commits. Log of the second set: /tmp/run/rr-t-sim2.log.
- Old builds: /home/user/wt/reader-r2-old (develop 73da8090a), /home/user/wt/reader-r2-r1 (release 1).
- Open: the browser run with a FieldWorks project, old and new app over a real sync, many seeds.
