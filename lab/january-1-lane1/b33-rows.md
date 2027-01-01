Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| #407 | `claude/late-edits-of-merged` | 773e2ac01 (put onto the newer code by lane 2, claude/lab-late-merged-on-batch32 15677c81e) |
| #412 | `claude/screen-reader-names` | d4d5bf650 |
| #415 | `claude/media-still-in-use` | 5ee8b5446 |
| #416 | `claude/search-allomorphs` | d7e75b509 |
| #417 | `claude/merged-text-after-reload` | 9b7d06aee (its changes, put onto the newer code for saving here) |
| none | `claude/lab-design32-fixes` (what a design review of batch thirty-two found) | aed59e5e8 |
| none | `claude/lab-batch33-lane2` (lane 2: late text in a merged word, screen readers) | 8966b5c2e |
| none | `claude/lab-batch33-lane3` (lane 3: files in use, allomorphs, merged text after a reload) | 6af4724f1 |
| none | `claude/lab-batch33` (this state) | 0c1b4beaa |

Rows whose commit changes:

| Pull request | Branch | Old | New |
| --- | --- | --- | --- |
| #144 | `claude/restore-entry-screens` | 96fbe1748 | 5934ad4ae |
| #167 | `claude/drafts-in-dialogs` | a841fe354 | df3dd223e |
| #185 | `claude/changed-by-others` | ac2bf9b91 | 0f20aa3ac |
| #251 | `claude/audio-in-fields` | 0db0b47fc | 22cbb58b8 |
| #298 | `claude/merge-dynamic-screens` | 8fa7eeb49 | 287fe68f0 |
| #302 | `claude/restore-version` | 22e8884c9 | 99202cf2f |
| #327 | `claude/whats-new` | 5fc8dfbaf | 46adb2629 |
| #380 | `claude/history-of-meanings` | 122d845fb | 39fc9c7da |
| #399 | `claude/save-names-its-start` | 87e160d08 | 51cf68f07 |
| #406 | `claude/restore-meaning` | 8f1d13697 | 2eba8adb5 |
| #413 | `claude/activity-names-in-project-order` | 6d891e62f | 7c7217215 |

Regenerate after the last merge with `python3 /tmp/run/b33-gen.py`: #144, #302, #380 and #406 have newer commits that lane 2's last state should bring.
