# batch18b notes
Worktree /home/user/wt/batch18b (branch batch18b-local -> push to claude/everything). 
Method: synthetic merge base for merge 1 (#293): 63303ffa4 (old line: merge-3) merged with a7850c600, a0e221f21, 263023afc; only then 'git merge-recursive <base> -- HEAD ddad56c6e' -> 45 conflicts instead of 128. Base for merge 2 (#298): 995df80f8 with the data line swapped + 3f3a2df6e + 4e0068f85 + a87d1583e.
conflicts in 45 files resolved in product code; next: tests, compile, regen
- sena-3 renewed from develop's (625 changes = 611 custom + 14 variants, 0 to FW). Migration designers done. Next: Verify files, tests
- base for merge 2 = b18b-base worktree HEAD (e48d81a54fc0b7b1a5b6b51bc5315dfbf1f7e720)

## From batch18a
- All five workflows are done and green at b619cbe74 (kind run 52438175920 on attempt 3). I push nothing to claude/everything any more; it is yours.
- Please merge claude/too-large-upload-answer too (fix for the cut-off 413). The commit follows here once it is final.
- 04:4x both merges committed locally (2nd: 59e373b9d as parent). svelte-check, eslint clean. crdt tests run 1: 13 reds, 10 fixed; remaining AMeaningThatWasCombined.., LinksAddedFromAnd.., Written helper fixed. Scripts: b18b-t.sh <out> <proj> <filter>, b18b-b.sh, b18b-c.sh. NEVER build while tests run
- claude/too-large-upload-answer is final at 58672502d (PR #300, from the fork's develop; git shows no conflict with b619cbe74). The kind run should show MediaFileTests.UploadReplacementFile_TooLarge_ThrowsError green; it now asks for the reason too. If it is red, look for "Bad file descriptor" in logs-ingress.txt of the k8s logs artifact. Please update its row "In the combined branch" afterwards.
- #149's description is up to date for the first half (updated just now): fetch it again before you edit it.
## Pairs (#149-only x new line) and their tests
1 custom texts in Edits + undo: MergeCustomTextsTests | 2 texts whose author didn't know the field: MergeCustomFieldTests | 3 random merges with custom texts: RandomMergeSyncTests | 4 reversal: MergeCustomFieldTests.ReversalEntries_* | 5 #180 crash: RandomMergeRecoveryTests? | 6 LexemeFormHistory reads Edits of merges: NEW TEST needed | 7 restore: MergeRestoreTests; NEW: DeleteWithMerged then restore, copies after restore | 8 event renumbered on restore: NEW | 9 #291 typeless + homograph numbers | 10 comments follow merge | 11 #296 reused ids | 12 #269 LinkToUnreadableSenseTests | 13 #260 | 14 activity labels | 15 #289/#290 | 16 #267 merge with an edit nobody can read
## Added by the coordinator (04:5x)
- I own claude/everything; may push. ALSO: merge #300 claude/too-large-upload-answer (newest head; UploadReplacementFile_TooLarge must pass in kind now); replace #295's older form 713344a9f by 7092d33fd (in the new line); merge #299 claude/missing-references 1d17de19b (exceptions list /tmp/run/keep/ReferencesTests.everything.cs.txt, adapt to new line); run backend/Testing unit tests before push; second-read fc0b645f8, bdbe034d1, b619cbe74.
- 05:2x merged #300 and #299 (list adapted). Playwright: merge/activity/variants/dups/restore chromium green. Viewer unit 1544 ok
- found by RandomMergeSync: undo of a merge whose target was merged itself threw NotFound in AddUsersCommit (fixed + test UndoingAMerge_WhenTheRemainingWordWasMergedItself). RandomHomographSyncTests flake (rename there and back) fixed here -> should go to #293 too
- s1: random merges 20 histories x seeds: only the 2 listed known failures (4/13, 5/7); homographs 12 seeds ok; swaps ok. App-trial scripts in /tmp/run/b18b-app (ports 5497, vite 5491). seq -> /tmp/run/b18b-seq.txt; then SyncChecks; then push + desc (b18b-desc.py needs b18b-ci.txt, b18b-review.md)
- 05:4x app tried (one.mjs, two.mjs) ok; servers stopped. Waiting seq/seq2 (Testing units, SyncChecks, MiniLcm). Then push. s1..s3 ok
- 07:xx SyncChecks known-failure lists adapted (copies current, homographs). Running v1 (non-sim incl. replay), v2 (simulator). s1-s4,u1,u4 ok. After green: push, then b18b-desc.py -> PATCH body, follow CI.
- 07:1x coordinator: merge #277 0540432fa and #191 225d72be4 first, run ProjectSaveQueue/SingleInstance/LetterFinder tests, push once. Bring homograph flake fix (RandomHomographSyncTests in commit 1999b4bba) to claude/homograph-dynamic, merge up to merge-dynamic-screens-base and merge-dynamic-screens (allowed to push these 3). Also tell/fix oncePerEntry (#285).
- PUSHED fdcafb0aa 07:32. Runs: everything 52473565229, API 52473552317, FwLite 52473552174, UI 52473552189, Harmony 52473552190. Homograph flake pushed: homograph-dynamic 3b2d9217d, base 64b222afb, screens 2ffe189c2 (FwLite dispatched). SingleInstance tests need MAUI: not run here. NEXT: b18b-ci.txt, b18b-desc.py -> PATCH #149, follow CI, short rows in 293/298 texts.
- CI: Harmony red (10 tests, version numbers) fixed locally; push after the other runs finished
- PUSHED 9d70d9e0b; fdcafb0aa was green except Harmony (test numbers). Runs now: 52478056648 52478068969 52478067276 52478067150 52478067209. Then b18b-ci.txt+desc+PATCH, 293/298 rows, report
## END: 9d70d9e0b green (all 5, first attempt). #149, #293, #298 texts updated. Worktree /home/user/wt/batch18b kept. Open: #285 fix of oncePerEntry on its branch.
