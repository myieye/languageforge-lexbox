# review324 (started Dec 30)
State: reading liblcm da7140f07 (used version); worktree wt/review324
- Matrix of plants run (/tmp/run/r324/matrix.out, scratch test Lab324.cs in the worktree, never commit): liblcm reports undefined field, bad ws in a run, run without ws, unknown/bad run property, bad guid/int/date. Silent: AUni in an unknown ws (dropped), unknown element, dangling refs (kept). Duplicate: only told by ReportDuplicateGuids, nothing dropped. Unknown class: file doesn't open.
- Untouched records are copied raw on save, so a broken record outside the lexicon loses nothing. #324 as it is blocks a project for a broken person, anthropology item, bible term (all CmPossibility).
- Plan: go on for texts, notebook, people, styles, scripture; stop for the lexicon; one catch in ExecuteSync, after pending merges; message with what to do.
- Built (uncommitted yet): outside-lexicon classes go on (UnreadableFwDataException.IsOutsideLexicon), scan by class ids incl. LangProject/LexDb, one catch in ExecuteSync, message says how to repair, Dispose doesn't throw again. Tests in UnreadableObjectTests + UnreadableFwDataSyncTests. Test loop: /tmp/run/r324/t.sh <log> <project> <filter>. Perf: Lab324Perf, /tmp/run/r324/big (25k words).
- Production check for Tim: FwHeadless logs already print "Project contains a corrupted record" today, with class.
- #325 read: no fault found so far. #326 read: only keyboard focus into the cut-off part (small).
