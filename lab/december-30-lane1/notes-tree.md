# Notes: tree of senses (started 05:05 UTC Dec 30)

Worktree /home/user/wt/tree (branch wtree = claude/subsenses-read-only).

- Job 3 later: #143 has 907b430c7 (already in #144, #302) and 2ebe13ef2 (merge up is mine). Merge claude/lab-tryout-22 40f657926 into batch25 too; conflict with variant links: keep the lab's side.
- Design: sync arranges Lite's flat order by FieldWorks' tree (SenseTree.Arrange), writes that order to Lite, then to FieldWorks. FwData API never derives a parent from neighbours.
- Table BEFORE (SenseMoveTableTests, on 80c5745bd): any place in list, up to 5 senses: 1042 cases, tree changed 427, Lite differs from FW after sync 451 (2nd sync changes them). No stored parents (up to 4): 202, tree 66, differs 87. With FW tree edits: 288+629 cases, tree 31+133, differs 77+213. New sense: 96, 35 become subsenses. FW project opened directly: 202, 66 wrong. Screen moves of whole groups: 310, 0 wrong. Lost 0, hangs 0.
- AFTER: same table all 0, but only with #260 (positions taken twice): without it 15 of 288 and 16 of 629 need a second sync. Decision: merge claude/unique-sort-positions into #308. UI: reorder list offers only siblings (sense-numbers.ts moveSenseTo). Playwright: /tmp/run/tree-pw.sh, port 5791.
- Job 1 code pushed on #308 (b47bd1974 + docs/tests commit); 222 sync tests pass. Left: FwData bridge tests, SyncTests, description, CI.
- Job 2 done: PR #347, claude/focus-after-delete 9e8829479 (develop). 3 Playwright tests pass.
- Job 3: worktree /home/user/wt/b25; merged 23, 22, #308, #143, focus, reader24 abbb2d4fa locally; lane 3's SubsensesOfMergedSensesTests copied in for a trial (not committed)
- DONE. #308 b11fab784; #347 9e8829479; claude/lab-batch25-lane1 3b493d554 (batch24 + tryout 22 + 23 + #308 + #143 + #347 + reader24 97ffb7fe9). #143 merged up: #144 239780807, #302 57d9fdbbc, #231 48c518c7b, #325 c1822a4cd.
- Lane 3's claude/fix-merged-subsense-place: its tests without its fix on batch 25: 33 of 37 pass. Two expect a move to take a merged subsense out, one a new sense under a parent (old rule), one another sibling order (q d c instead of q c d). Its code in MergeSync isn't needed any more; keep its tests with these four expectations changed.
- Upstream test UpdateEntry_MoveSenseBetweenSubsenses expected the old rule; changed.
- CI (Fork FwLite) started on #308 and batch 25; not waited for.
