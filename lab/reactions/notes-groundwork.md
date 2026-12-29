# Notes: groundwork. Started Dec 29 04:30 UTC. Worktree /home/user/wt/groundwork (local branch lab-gw -> claude/lab-groundwork-together)
## My list of what could go wrong on day one (written before testing)
1. Search table stale/empty/doubled after the rebuild (rebuild uses other write path than the interceptor; #282 skips when text same)
2. Search table already wrong before the update: #282 no longer repairs at next edit -> rebuild must refresh
3. Kill mid-rebuild / mid-migration: search table and projected tables disagree; stale lock
4. Two processes open at once (FwLite app twice, or app + FwLiteWeb): both migrate/rebuild; second times out
5. #119 with #180 (merge in fork) and #267 (guard): filter must read the fork's db, not the live one; the snapshot must say what FwData has
6. #119: deleted item skipped, but then next sync must remove it, not loop
7. Memory/time of first opening, FwHeadless first sync, request timeouts (100 s)
8. Old apps with new server, new apps with old server; mixed for weeks
9. Rollback: older develop with migrated DB (dropped FK, migration ahead), older EF search table; new again
10. Oldest saved projects: many migrations + rebuild + search table versions
11. Writing system changes by sync now rewrite the search rows (#282): a sync that adds a ws in 20,000 words
12. Fork (copied db) of #180: search table in the fork copied back? rows right after merge swap
13. EF migration order with migrations newer in develop upstream
## State 05:05 UTC
Head 4008e8498 pushed = 7a483cf67 + #267 9458a98b7 + #299 1d17de19b + #119 5f29ba847 + #282 263023afc. Fork API + FwLite GREEN there (runs 52449171361, 52449167944).
Conflicts: FlexBridgeMetadataCacheTests (two collections -> LiblcmCollection also for ContainsCommitTests), SyncTests usings.
builds.sh (7 seeds, STALE=1): data same, search table 0 wrong after rebuild, also on old after rollback.
Upgrade (42, sim worktree /home/user/wt/groundwork-sim): 7 pass, 35 only log noise as before.
stuck.sh 3 seeds: develop blocked by add+delete; this build frees it; back to develop works.
Harness bug: old cross.py used "/gloss/en" (lowercase) and ignored failed syncs on develop -> earlier README claim "rollback 105 of 106" was weak; fixed + syncok.
New test DeletedListItemTests.cs (10 pass) uncommitted in worktree. TODO: fails without #119?, large, kills, two processes, cross items/rollback.
Untracked harness copies in worktrees: don't commit (OtherBuildTests.cs, LargeProjectTests.cs, CrossBuildTests.cs under backend).
05:25: committed 4ac510f25 (test, not pushed yet). Large 20k: large-run.sh app|server|import in /tmp/run/gw, log /tmp/run/gw/large/big/log.txt. IMPORTANT: FwHeadless keeps no search table; old README's "App" numbers lacked it. APP=1 added. App first opening 34 s 457 MB (+164 MB disk), 7,011 planted stale search rows all repaired; delete PoS w/ 3,703 uses 28 s->3 s; no #119: 10/10 DeletedListItemTests fail.
06:15 pushed final head with page; waiting CI
07:00 DONE. Final head dd9275b3c, Fork FwLite 52462329717 + Fork API 52462332336 green. cross items 10/10 ok (README says 7). Extra worktrees removed; groundwork kept (3 untracked harness copies under backend).
