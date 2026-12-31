Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| none | `claude/lab-harden399` (required condition, shared cases, unsaved work by user) | ba5eb6f71 |
| none | `claude/lab-reader30` (reader of batch thirty) | 101c25566 |
| none | `claude/lab-reader30-lane2` (reader of lane 2's part) | 64b73f4ad |
| none | `claude/lab-shipped-setting` (merges not repeated, #143) | c93dded4a |
| none | `claude/lab-reader143b` (#143 at c62bd8bdb: restored words that need nothing are left alone) | 2047cde6d |
| none | `claude/lab-batch31` (this state) | c95fb34dc |

Rows whose commit changes:

| Pull request | Branch | Old | New |
| --- | --- | --- | --- |
| #143 | `claude/restore-entry` | 46fcba671 | c62bd8bdb |
| #157 | `claude/part-of-speech-edit` | 07bde540a | 9cb80c43a |
| #167 | `claude/drafts-in-dialogs` | d7f1f8465 | 03571e2bb |
| #185 | `claude/changed-by-others` | 6fda5885e | 0ab316dca |
| #186 | `claude/comments-mark-read` | 5dbf16422 | 46df0cbf7 |
| #251 | `claude/audio-in-fields` | 8a46f6ce3 | 0db0b47fc |
| #303 | `claude/custom-fields-4-screens` | 82ded8e38 | 01efecdf8 |
| #336 | `claude/plugin-write-approval` | 26fa6473a | 735eb0b4d |
| #349 | `claude/collect-from-word-list` | f104d3a1f | 1a6de69a6 |
| #354 | `claude/comment-on-meaning` | 7a93c7e26 | 129ef4ed1 |
| #355 | `claude/add-words-two-windows` | 9ce125f57 | 0436f854a |
| #365 | `claude/add-words` | e0c9b6584 | bdcfe7eeb |
| #373 | `claude/add-words-late-answers` | 83614832d | 4fa632590 |
| #374 | `claude/add-words-windows-only` | d76cab1c7 | 698504465 |
| #375 | `claude/word-list-only` | 58bc97cfe | 1661b77e4 |
| #390 | `claude/typed-while-word-is-saved` | cbbec92af | 65157952c |
| #396 | `claude/larger-system-text` | 58a519860 | bd948c768 |
| #399 | `claude/save-names-its-start` | 0183588aa | 937e5963a |
| #400 | `claude/keep-typed-when-turned` | bd0f1332e | 705f20e26 |

The old commits are the newest ones of each branch in batch thirty, by git; compare with the row in #149. Only the changes are here, not the newest heads themselves: #125 d87cbd4bc, #126 55e336338, #127 eccbfc29d, #162 0ce2055f8, #192 c8d751a86, #298 7708251cc, #362 b9e433309, #388 e1665cd4a, #392 6ed2b4cdb, #397 8d61449ea and #398 c7b51121a (through claude/lab-reader30 or its second one), and what was merged up from #143 into #144 9ce6c407f, #231 871bf1b3d, #302 e2321ef10, #325 80b22bfa6 and #380 be928e9d9. Not on #321, #325 and #397 yet: the newest #303.
