# whatsnew
- PR #327 claude/whats-new ce2a6af09; CI 52650022545 (FwLite), 52650022515 (UI), queued at hand-back
- claude/lab-whats-new-on-everything 6d8ea3c80 (everything 025d501a7 + 9 headlines); CI 52650019908
- Remembers ids of shown headlines (preference WhatsNewSeen), no versions. First start = no WhatsNewSeen and no AppLastUrl.
- Merge clashes: HomeView.svelte (ours; put WhatsNewHomeRow above "Local"), *.po (ours, extract, add the translator notes again), ProjectSidebar: `views` also needs add-words and duplicates.
- A .NET build in the same worktree rewrites the generated types and makes a running Vite reload: Playwright tests fail then.
- The ux-expert skill runs in a fork: without the brief in `args` it answers something else.
- PR 2811 upstream is an issue; the pull request is 2798.
