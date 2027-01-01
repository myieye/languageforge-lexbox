# ground2, worktree /home/user/wt/ground, branch claude/lab-groundwork-faults
- 23:40 started; reads guide, diff, release1 review.
- My own risk list (before reading the tests):
  WS1 hidden, then shown again; WS2 hidden then deleted; WS3 hidden + name edited in FW Lite; WS4 hidden in FW, added anew in FW Lite; WS5 same code in both lists; WS6 the order when a hidden one is in the middle
  L1 turned around on both sides; L2 deleted on both sides; L3 single-entry path (viewer save) adds before it removes; L4 moved sense + link both; L5 order of remaining components after the removal round
  M1 "-1 new commits"; M2 other users of the -1; M3 hg code 1 vs 255, empty hub
  R1 reset with missing folder; R2 status after reset; R3 reset and next sync
  H1 gap + older peer; H2 retry of push; H3 count = what is sent; H4 finer times from old versions; H5 whole ms at the head
- L3 was real (viewer save that turns a link around: lost in CRDT, exception in FwData), fixed in EntrySync.SyncFull(single); UI -1 fixed with test. WS and other link risks pass. Next: commit those, 230881b90 (test file doesn't exist here: take only its test), p1-p3, planted bugs, page.
- 00:06: -1 UI and link commits made (987f31726, 271c0adca). Uncommitted: 230881b90 cherry (+SearchIndexStaysCurrentTests ignores pragma_table_info), p1 (must check: does Chorus say Sync success when push fails?), p3 with debug dump line to /tmp/run/ground2/sr.txt (remove). /root/.dotnet builds slow, 3 helpers
- p1/p2/p3 in the working tree; experimenting for p1 with 'hg serve' as the hub in a throwaway test (ServedHub*, to be made permanent or removed)
- 230881b90, p1, p2, p3 committed and pushed. p4 was already in 1314ed47a. Next: 5+ plants, then page
- plants: 1 deleted ws recreated, 2 second round with old links (both only caught by my new tests), 4 ms of head, 5 retry of edits in the head's ms (caught), 6 '<= 0' in SendReceiveService SURVIVED -> test in ContainsCommitTests, 7 count without the gap: needs db or Harmony CountMissingCommitsTests; 8 p1
- scripts written to lab-notes/groundwork (backup.py, unreadable.py, checks.sql), being tested with Sena-3 (public, /tmp/Sena3Fixture) and local postgres /tmp/run/ground2/pg port 5434 (stop+remove at the end)
- 00:45 scripts tested (backup/unreadable/checks.sql OK; backup now says LACKS_n), empty marker tested in InterruptedSendReceiveTests (uncommitted), pg removed. Harmony order 13,14,15,16,2,9 + 2b8541e merges clean and is identical to backend/harmony. Writing behind.py (old snapshot / reset) and the page
- 01:00 page+scripts pushed a66f4d7562984fed84c314336c17bac94ccbdf90; CI Fork FwLite + Fork API dispatched. Left: read CI, list of PRs with held commit
- 01:25 final head e29076290; waiting for CI 53063541256 (API) 53063539076 (FwLite); then report
- 02:00 CI green on e29076290 (API 732; FwLite all). Done; only the report is left.
