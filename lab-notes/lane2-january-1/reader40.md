# reader40 worktree /home/user/wt/r40, branch claude/lab-reader40-lane2 from 00c40e239
- 04:02 started
- FTS5 index: python test: under SQLITE_DBCONFIG_DEFENSIVE "CREATE INDEX ... may not be indexed" -> migration fails -> project can't open. Documented way: table EntrySearchRow(EntryId PK, RowId), delete by rowid AND Id, fall back to scan: 0.48 ms vs scan 9.4 vs index 0.49. Decision: replace index by that, self-healing hint.
- 78ab689e5 read: equivalent. 8f6c01497: also adds merges stored with intoId (older app). 
- 04:09 FTS row table written (migration 20270101050000), Job2 code written in all listed places + LateEditsOfMerged, BroughtBack, IsInMissing, RestoreDeletedPart. Tests to write
- 04:19 RepeatedMergeTests 29 green, FTS tests 93 green; next: red check with old code, commit FTS, split commits A/B, #288
- 04:33 committed FTS, job2 A+B (r40), A for #288 in r40b branch r40-tmp-288 (not pushed). Now: instrumented random merge run (Merges.cs, JsonPatchChange.cs are changed for that, git checkout them after!)
- 04:39 pushed #288 46e485141 (371 merge sync + 237 tests green); r40 pushed. no repeats in random merges. Now: new tests LargeProjectQuery/Wal, planted bugs
- 04:45 six planted bugs all found, reverted; final sample runs
- 04:55 done, all pushed
