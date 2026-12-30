# review324 (started Dec 30)
State: reading liblcm da7140f07 (used version); worktree wt/review324
- Matrix of plants run (/tmp/run/r324/matrix.out, scratch test Lab324.cs in the worktree, never commit): liblcm reports undefined field, bad ws in a run, run without ws, unknown/bad run property, bad guid/int/date. Silent: AUni in an unknown ws (dropped), unknown element, dangling refs (kept). Duplicate: only told by ReportDuplicateGuids, nothing dropped. Unknown class: file doesn't open.
- Untouched records are copied raw on save, so a broken record outside the lexicon loses nothing. #324 as it is blocks a project for a broken person, anthropology item, bible term (all CmPossibility).
- Plan: go on for texts, notebook, people, styles, scripture; stop for the lexicon; one catch in ExecuteSync, after pending merges; message with what to do.
- Built (uncommitted yet): outside-lexicon classes go on (UnreadableFwDataException.IsOutsideLexicon), scan by class ids incl. LangProject/LexDb, one catch in ExecuteSync, message says how to repair, Dispose doesn't throw again. Tests in UnreadableObjectTests + UnreadableFwDataSyncTests. Test loop: /tmp/run/r324/t.sh <log> <project> <filter>. Perf: Lab324Perf, /tmp/run/r324/big (25k words).
- Production check for Tim: FwHeadless logs already print "Project contains a corrupted record" today, with class.
- #325 read: no fault found so far. #326 read: only keyboard focus into the cut-off part (small).
- Committed locally in wt/review324 (branch review324 -> push to claude/unreadable-fwdata). Bridge tests 10/10, SyncWorkerTests 22/22. Sync test being fixed.
- Trial merge with lab-groundwork-together in wt/review324-gw (detached, not pushed): 33 tests pass, among them a new UnreadableFwDataSimulationTests (4 kill points): stops, pending merge is published anyway, syncs after the repair. Keep as /tmp/run/r324/keep/UnreadableFwDataSimulationTests.cs for whoever merges the two.
- Planted bugs for #325 running: /tmp/run/r324/mut325.txt, worktree wt/review325 (don't touch while it runs)
- #324 pushed 95b6ab35b. Devin first took the old commit by itself; ask for 95b6ab35b after it.
- Lab: branch labcf in wt/review324, merge with #324 staged, FwHeadless tests 42/42 pass; two more suites running (seq2.sh), then commit and push to claude/lab-cf-loss.
- #325 planted bugs: 7 of 8 caught; the uncaught one (undo without the "knew the field" check) needs a text from before the field was synced, very rare.
- #325 real app: /tmp/run/r324/app (port 5572, vite 5571 pid in vite.pid)
- #325: CI failed because EntryRestoreTests lists every stored type and didn't know the custom field definition; test added (a2d239cbe), merged into the lab (c54e5e29b). Real app: undo and restore work at 390 and 1280 px.
- #326, #193: CI green. Descriptions being updated; Devin running on 95b6ab35b and 3062885b1 (devin.sh).
- DONE. #324 at 0894786f8 (no record texts in error reports), #325 a2d239cbe, lab 7d5e011db. CI runs started, not read. Worktrees review324 and review325 can go.
- For the groundwork merge: conflicts in LcmUi, FwDataMiniLcmApi, CrdtFwdataProjectSyncService, docs are "keep both". Add /tmp/run/r324/keep/UnreadableFwDataSimulationTests.cs (also on lab-cf-loss).
