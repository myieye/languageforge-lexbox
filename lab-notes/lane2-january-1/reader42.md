# reader42 wt /home/user/wt/r42 branch claude/lab-reader42-lane2
- open question decided: not listed (b36 newest merged in). Built in CrdtMergeApi.GetReadCommits, 14 tests green. /tmp/run/reader42/cure.py applies it to another worktree
- fuzz: 144 random merge histories new seeds 0 lost, agree+rebuild. old test build: refused/comes back, no exception. 5000 edits merge 556ms under load. s288 in /home/user/wt/r42p (branch r42-288, push HEAD:claude/merge-dynamic). Histories CI run 53093550200 (branch claude/lab-reader42-histories, delete later)
- cure on #288 f5f252f03 pushed; r42p has branches r42-298b r42-298 r42-407 (407 uncommitted cure part until s407a tests pass). plants: /tmp/run/reader42/plants.out
- all 7036: kept 2120, 0 gone, twice 394, back 57, 0 differ (CI 53093550200 green)
- follow-up commit 430e07dac (one scan) on #288; local branches merged up; tests up.sh -> up.out; then push r42-288:merge-dynamic r42-298b:..-base r42-298:..-screens r42-407:late-edits-of-merged; r42 has one.py applied uncommitted
- plants ok so far; PR texts pr.py (needs plants text, CI ids); stack pushed, CI ids in cis.sh. NEW from coordinator: notes-design37.md on origin/claude/lab-lane1-january-1, check (a) TakeAlong throws, (b) old app texts
- (a)+(b) cured: /tmp/run/reader42/retry.py ROOT [407]; r42p on r42-407 has it uncommitted, tests green. next: docs, wide tests, lab r42, histories again on CI, PR texts (pr.py)
- pushed 407 67ee2daef, lab 87460a7b6; CI 298 53098100775, 407 53102877206, lab 53102882772, histories 53102871985. PR texts: up_pr.sh 298text 407text histtext. Left: read CI, final PR text, delete branch lab-reader42-histories, worktrees r42p
## FINAL: format final. #288 430e07dac, base f15ed46c1, #298 2d9a46200, #407 67ee2daef, all CI green; lab merged in b36 e8b21b16f. all 7036 again: 2120 kept 0 gone (53102871985). PR texts done. Worktree r42 left
