# release1-kind (January 1, 02:15 UTC)
- No earlier kind run on any claude/lab-groundwork* branch.
- claude/lab-groundwork-kind be4248487 = e29076290 + workflow, actions, E2E tests. Never merge. Run 53072603841 by workflow_dispatch.
- Expected red: round trip test at its last step (no live updates). Release 1 lacks #160.
- claude/lab-release1-fixes 45438d4f9 = e29076290 + a unit test that failed + merge of #160.
- Left out: two-devices-{access,custom-fields,media,merge} and live-updates-reconnect, they need screens or code that release 1 lacks. New: two-devices-offline.
- 02:56 UTC: run 53072603841 done: Integration 177/177 (1 skipped), HgIntegration 18 (2 skipped), Lexbox Playwright 101 (1 skipped), E2E 4 of 5. Red: only the live update in the round trip test, twice, as expected. Versions reported: fork-be4248487….
- New on claude/lab-release1-fixes 535a2c45e: rollout page, locks.py (EF waits forever for a lock left by a stopped migration; the old server can't remove it).
- claude/lab-release1-fixes-kind 4f2318824 (kind branch + fixes, never merge): kind run 53078817626. Fork API on the fixes: 53078819747.
- 03:24 UTC: Fork API 53078819747 green. Kind run 53078817626: images built, E2E and HgIntegration still queued. Open: read its E2E job 164369741936; the round trip test must pass to its last line.
