# notes-speed29
23:57 start; worktree made by me (was missing)
00:09 harness in /tmp/run/obn (rel=develop, mid=batch 27, new=batch 29; worktrees obn-rel, obn-mid, obn-new -> speed29). matrix --groups running into m-groups.log, across.py (FwHeadless of one version, then another) into across.log, SyncChecks.Upgrade into speed29/upgrade.log
- A process remembers which paths it upgraded: never reuse a device path in one run. develop can't open a file that a newer one upgraded (FOREIGN KEY failure); expected.
- Static: no change to LcmCrdt/Changes, Migrations, kernel or harmony between batch 27 and 29.
00:12 SyncChecks.Upgrade: 42 ran, 42 passed, 0 skipped. matrix groups 20 of 20 cells OK (first 10 groups; names not in FEATURES were left out by the script's filter, run after)
00:23 matrix all 32 cells OK (incl. 'all' with b29 + b27 + develop). Speed project made (base/), web builds running (web.log)
00:37 across.py done: 123 runs, all EQUAL, none PROBLEM. randomly.py 100 16 running (new3)
00:45 random 16 of 16 equal (seed 100: a loop, second sync deletes a link, known). late.py in late.log. Servers stopped. Next: B with turns.sh
00:56 B running: speed29/b1.sh, results in speed29/out, table: table.py <tag> rel mid new. word: open costs two more queries than develop (variants); same in batch 27 and 29
01:21 A written up in lab/old-beside-new/README.md. B: machine at load 20-35, so processor time counts. b2.sh is the trimmed list (b1 stopped); one "large" run of batch 27 was lost by my own rm
02:01 DONE. Results in lab/speed-29 and lab/old-beside-new on claude/lab-speed29. No code changed. Worktrees obn-* and data removed.
