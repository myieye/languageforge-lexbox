# formats 2 (start 07:30 UTC)
- worktrees /home/user/wt/f2a (custom fields #202 up), f2b (review mark #304, #308), later lab claude/lab-formats-2
- Decisions: (1) one change type, explicit member "Removed":true; missing Seen = mark that saw nothing readable (Seen [] in the snapshot), so "changed since".
  (2)  SetSenseParentChange becomes SetParentChange:Sense, member ParentId. The two classes differ (reversal refuses loops, sense stores what it gets), so no generic class. C# class name stays SetSenseParentChange, so nameof() no longer gives the $type: use SetSenseParentChange.TypeName.
  (3) EditCustomFieldDefinitionChange: every member optional; explicit null for Help/DestinationClass/ListId means none.
- pushed: #202 47bf9ad4d, up through 203, 222, 303, 321, 314; #308 4ecc45c59; #304 c3a862e4d. Local until tested: f2-rms (#309), f2-cft 8ed1535ac (#314), claude/lab-formats-2 (wt f2lab). Logs f2-*.log
- the clash of batch 24 with lane 1 in MoveSense is solved as in the local claude/lab-batch25 (abad1b0f2)
- descriptions: python /tmp/run/f2_desc.py
- DONE 08:22. claude/lab-formats-2 498dd7c28. All pushed, also #309 ab9e41e4b, #314 8ed1535ac, #325.
- Lab runs: LcmCrdt.Tests 901 of 902 (the audit's verified file, then accepted and rerun, 109 green), FwLiteProjectSync 404, FwLiteShared 19, viewer unit 373, svelte-check. Built: SyncChecks, FwLiteWeb, MiniLcm.Tests, bridge tests, LcmDebugger, Testing, FwHeadless.
- Planted in #304: null Seen as removal, removal not counted as a change: 7 tests fail.
- A later unreadable mark doesn't replace an older readable one that still holds (it saw less): that word stays reviewed until the next change.
- Not run: SyncChecks replay (its known failure has the new name), 303/321/325 on their own, MAUI, CI on the lab.
- Lane 3 (views) isn't in the lab. After merging it, accept StoredFormatAuditTests' verified file.
- #202 CI: only Harmony's timing test failed.
