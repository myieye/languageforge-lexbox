# ground (release 1 faults), worktree /home/user/wt/ground, branch claude/lab-groundwork-faults
- Commits are local first, pushed after their tests ran. 3 Harmony commits (fork PR 2 + 9, 18d98ca68), then r1.mbox 1-9.
- To do: build+test all, then src reverted (git show 38505400b:file) to see tests fail; packed build; Fork FwLite/Fork API; groundwork.md
- 23:15 Before-run of Harmony tests: 21 fail as expected. Sync tests with fixes pass (60). Packed Harmony build OK. CI: throwaway branches ...-try (with) and ...-before (without fixes), delete at the end; local postgres in /tmp/run/ground/pg port 5433, worktree /tmp/run/ground/before: remove at the end.
- I made one throwaway commit with the hook off (only on -before). In a fresh worktree run pnpm install in frontend first, or the hook silently doesn't run.
- 23:50 all pushed; final CI on the branch started; throwaway branches/worktree/postgres removed. Open: read CI, report.
