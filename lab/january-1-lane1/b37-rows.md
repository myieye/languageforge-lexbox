Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| #428 | `claude/logs-without-texts` (the code is here as 9b321dcbb and ca05cb037) | 220b5aa2e |
| #429 | `claude/new-translation-in-activity` (the code is here as cde8fd996) | fcd8dfdda |
| #430 | `claude/large-dictionary-speed` (the code is here as 78ab689e5, 3970ecb84 and 89d14e9fb) | e56f1d946 |
| #431 | `claude/hidden-writing-systems` (the code is here as 3b5b00a37 and older commits) | 0b7f67be2 |
| #432 | `claude/messages-beside-buttons` (the code is here as c6d6d7644 and a3a6ca9bc, in a form for the screens here) | befb9c6ad |
| none | `claude/lab-merge-records-seen` (lane 2: a merge records what its author had seen) | a1fcb6282 |
| none | `claude/lab-large-dictionary` (lane 2: speed with 40,000 words) | 02d52dd1c |
| none | `claude/lab-texts-36` (lane 2: corrections of the texts) | c99882f93 |
| none | `claude/lab-hour-41` (lane 2: an hour of work on two devices) | 87fedcce2 |
| none | `claude/lab-reader40-lane2` (lane 2: a reader of the speed, and repeats in merges) | 44144a396 |
| none | `claude/lab-reader42-lane2` (lane 2: a reader of what a merge stores) | 87460a7b6 |
| none | `claude/lab-guard43` (lane 2: messages beside the buttons, and a constant for late edits) | ffde53f9c |
| none | `claude/lab-batch36-lane2` (this state, batch thirty-seven) | 192651811 |

Rows whose commit changes. The code of each is here through lane 2, as commits of its own:

| Pull request | Branch | Before | Now |
| --- | --- | --- | --- |
| #288 | `claude/merge-dynamic` | b1b51fdc5 | 430e07dac (put onto the newer code by lane 2) |
| #298 | `claude/merge-dynamic-screens` | fef993572 | 2d9a46200 (put onto the newer code by lane 2) |
| #407 | `claude/late-edits-of-merged` | 773e2ac01 | 67ee2daef (put onto the newer code by lane 2) |
| #258 | `claude/interrupted-send-receive` | ae1290397 | bed13833e (put onto the newer code by lane 2) |
| #324 | `claude/unreadable-fwdata` | acabbae25 | bf5413d8f (put onto the newer code by lane 2) |
| #191 | `claude/letter-bar` | 04629cfff | d97204553 (put onto the newer code by lane 2) |
| #192 | `claude/search-index-only-when-changed` | 72faa293b | 546f7ed56 (put onto the newer code by lane 2) |
| #379 | `claude/photo-and-sound-in-list` | 7b4ef144c | bebb7e79c (put onto the newer code by lane 2) |
| #427 | `claude/drafts-survive-kill` | 60c195b48 | fa92180ed (put onto the newer code by lane 2) |

Not here yet: #385 54abe89cb and #331 6d3959d21 (both wait in `claude/lab-batch38`).
The translations of #424 are a pull request of their own; only those that a rewording had dropped are here.
Regenerate with `python3 /tmp/run/b37-gen.py` (reads /tmp/run/live149.md); `b38-cover.py` counts which lines of the cherry-picked ones are here.
