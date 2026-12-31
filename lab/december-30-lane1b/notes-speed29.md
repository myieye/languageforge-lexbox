# notes-speed29
23:57 start; worktree made by me (was missing)
00:09 harness in /tmp/run/obn (rel=develop, mid=batch 27, new=batch 29; worktrees obn-rel, obn-mid, obn-new -> speed29). matrix --groups running into m-groups.log, across.py (FwHeadless of one version, then another) into across.log, SyncChecks.Upgrade into speed29/upgrade.log
- A process remembers which paths it upgraded: never reuse a device path in one run. develop can't open a file that a newer one upgraded (FOREIGN KEY failure); expected.
- Static: no change to LcmCrdt/Changes, Migrations, kernel or harmony between batch 27 and 29.
00:12 SyncChecks.Upgrade: 42 ran, 42 passed, 0 skipped. matrix groups 20 of 20 cells OK (first 10 groups; names not in FEATURES were left out by the script's filter, run after)
