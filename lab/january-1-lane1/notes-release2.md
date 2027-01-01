# release2 (10:25 to 11:40 UTC, January 1)
Branch claude/lab-release2-together, worktree /home/user/wt/release2. What is in and out, and what is left: lab-notes/release2/contents.md on it.
- Work folder /tmp/run/r2. run.sh PR.. merges pull requests and solves conflicts by projecting batch38 on the lines both sides have (resolve.py). compare.py is on the branch too. th.py [-l] FILE PATTERN.. takes single hunks of batch38, tj.py PREFIX COMMIT.. all hunks that come from these commits, joins.py backend|frontend cmp3.txt lists joining commits. j.sh "subject" "body" -- paths commits. b.sh PROJECT builds, sc.sh runs svelte-check.
- After a build, look at IMiniLcmJsInvokable.ts: a missing JSInvokable attribute only shows there.
- resolve.py breaks saved JSON test data and can drop a [Fact] or an attribute. All JSON files were checked; the names of all tests of the pull requests were compared with the branch.
- MergeSync keeps PlaceSubsensesOfMerged, because #308 is out. batch38 has no such method.
- MAUI wasn't built, Playwright and backend/Testing weren't run.
- CI: Fork FwLite 53132518199, Fork API 53132520470 on 41186d0ca.
