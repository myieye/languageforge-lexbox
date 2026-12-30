# Release 1 with #324 and #164

- 07:50 b24fg: #164 merged without conflict (a6a5d57ff, not pushed yet). Measuring worktrees: gw-dev (develop), gw-p324 (acabbae25), gw-set (942f49f14).
- Harness: /tmp/run/r1/Race, console program with the real FwHeadless services; built as backend/Race in each worktree (excluded from git).
- By reading: FwHeadless has one queue, but the sync-harmony route and creating projects run beside it.
- 08:20 measuring runs: /tmp/run/r1/batch.sh -> results.txt
- 08:45 results so far: 720 loads (30 rounds of 6 at once per tree, 180 each): liblcm reported an unreadable record 0 times on every tree. Failures are at load (class names, thrown by LoadCache) or at close (shared WS store), so #324's check never sees them. 6 SyncWorkers at once: develop 5 of 6 fail at closing, p324 5/6, set 1/6 (chance), with #164 0/6. Routes (queue + sync-harmony + creation): 2 of 3 harmony-only fail on all but #164.
- Disk full (tmpfs, 1 and 6 MB free, develop's 6 projects, first sync): all fail with clear errors, all 12 right after there is room again.
- FwHeadless: Recreate strategy, so never two pods.
- 09:20 fixed my new test (own provider); fin.sh runs it, plant.sh the three planted faults in gw-set. Descriptions of #324, #164 updated. To do: fill @@PLANT@@, commit, push, dispatch CI, remove gw-* worktrees.
- 09:50 done. Head pushed. CI 52720804827 (API) and 52720809659 (FwLite) run on 407d9ccfe; only lab-notes changed after it. Measuring worktrees removed; raw results in /tmp/run/r1/results*.txt.
