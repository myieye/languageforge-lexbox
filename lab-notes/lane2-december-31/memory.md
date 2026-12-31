# memory, started ~17:59 UTC Dec 31

Worktrees: memory (claude/lab-memory), mem-page (claude/page-memory from develop), r33-407 detached (#407). Scripts in /tmp/run/mem (page.mjs = one action many times; diff.mjs, who.mjs, lay.mjs = heap snapshots).

## Page

- No detached nodes, no growing listeners per action, in develop or ours.
- LEAK A (develop): console.debug('[Dotnet Proxy] ...', args/result): Chromium keeps the last 1,000 messages with their objects, also WITHOUT devtools (con.mjs, proven). Activity: 2.8 MB a visit. Bounded by 1,000 messages, but that is >100 MB. Fix: names only in a release, objects in dev/dev channel.
- LEAK B (develop): Svelte 5.60.2 keeps every value a resolved {#await} showed (untracked_writes global), fixed in 5.62.0. Only Activity uses it in a loop. Fix: svelte 5.63.0. Test await-block: 50 of 50 alive before, <5 after.

## #407

- 288f81ad3 loses one case: sync nearby interrupted between receiving and the late step, then first upload. The old code did that but ALSO brought back what the merge had left out, in the ordinary flow (nearby sync, merge, upload). And at 288f the same still happens when the other person uploaded first (test fails).
- FIXED (f8c85f1bd, 06a29aefe on claude/late-edits-of-merged; cherry-picked to lab-memory): others' undated commits count if they arrived (rowid order) after this device's own merge/edit of that id. 0.9 s after first download, 1.6 s after first upload (42,000 commits). Tests: 3 cases + 2 counting rows read.

## PR #421 claude/page-memory (from develop) : console + svelte 5.63.0

- soak 12 min with app-mem: page heap 44 MB at 145 loops (ours before 163 at 212, develop 118 at 224), flat from minute 2.
- Pictures, recordings (demo project, 160 repeats): 5-6 object URLs alive, no growth. Receiving 120 changes from a second window: no growth.

## Backend: no leak, no pull request

- gcdump live after forced GC: dev 35.9->37.3 MB, ours 46.8->45.5 MB. See lab/memory/README.md for the parts.
- L3 of this machine is 260 MB, so .NET's gen0 budget is huge: backend numbers here overstate a laptop's.
  Not tested: Windows/WebView2, Android, iOS/WebKit (whether WebKit's console keeps objects too), FieldWorks projects, a real day.
- 13 min, laptop-like gen0 (10 MB), malloc arenas 2: develop level at 415 MB from minute 5, ours at 475-500 (falling at the end).
- Runs: Fork FwLite 53017684072 green at 489df981e; 53021359165 running at 2026ee589.
