# batch33-lane2: worktree /root/wt/batch33, branch claude/lab-batch33-lane2. Logs /tmp/run/b33. PR worktrees /root/wt/b33-407, /root/wt/b33-413

## Done

- Merged onto f51d7bef5: lab-late-merged-on-batch32 15677c81e (no file changed on both sides), then lab-batch32 fc22d76ea (lane 1, contains f51d7bef5; 9 files on both sides: 8 .po + type config). bcaf68946.

## Decisions

- 2a: instr for the TakenAlong query. 2b: ActivityChangeInfo.KeptFrom, computed from MergedHere at that commit (no stored data); only when exactly one was merged there then. Component lib/merge/KeptAfterMergeNote.svelte in Activity list + detail, History, "What changed".
- 4: labels, viewer (from the change) AND backend (ActivityChangeInfoResolver): words + examples vernacular first, everything else analysis first. On #413.
- Small histories: ALL_HISTORIES_PART=1/3 added.
