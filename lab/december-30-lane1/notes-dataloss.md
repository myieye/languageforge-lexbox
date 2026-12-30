# dataloss job (A: #324 into groundwork, B: killed sync + undo, C: links of a moved meaning)

Worktrees gw, try, atomic, restore under /home/user/wt.

- A DONE: claude/lab-groundwork-together 671df2820. 216 sync worker tests, 43 bridge tests, #324's sync test pass. CI fork-fwlite, fork-api started, unread.
- B: reproduced (seed 5 history 7: s275 s277 s280). The state: FwData + Lite have both merges, snapshot old, no pending_merge record; Lite undoes; next sync deletes the word again.
  Only FwHeadless syncs with FieldWorks. Apps only import. FwLiteProjectSync's command line and LcmDebugger do sync without a record: developer tools.
  New tests (try worktree; the first two also for #180): OrderOfWritesTests, NoAppSyncsWithFieldWorksTests, RandomMergeRecoveryTests.BothSidesMerged_... (17 stops). Harness: a sync killed after saving gets its snapshot.
  SQLite synchronous is FULL (2), also with WAL. state.json content is flushed, its rename isn't: fine where the file system keeps the order of renames (ext4, xfs); not tried.
- C REAL, already without #302: #143 (claude/restore-entry). Component link to a meaning that was moved before: 4 of 8 cases lost. Fix in EntryRestoreService.GetLostLinks (restore worktree). Combined app keeps the link's entry up to date, check with the same tests.
- #233 (073a48b3e) doesn't touch EntryRestoreService: it relinks reversal entries in the FieldWorks sync. No duplicate of the fix for C. The one conflict of #143 with the lab branches is with the variant links there, not with #233.
- DONE. Heads: groundwork 671df2820 (CI green), #180 b11171f67 (tests), #143 907b430c7, #144 72bddd804, #302 8a6846ba6, lab-tryout-22 40f657926. CI of the last ones started, unread.
- Control: with pending_merge deleted after the stop, 13 of 17 cases lose A and a1-a3, so exactly the record makes the difference.
- #288 #293 #298 keep the old harness: they don't have #180, so there the state is possible.
