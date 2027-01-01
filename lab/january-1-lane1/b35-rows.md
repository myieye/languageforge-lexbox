Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| #421 | `claude/page-memory` | 1a1a62b3a |
| #422 | `claude/diff-by-words` | 80f3b3474 |
| none | `claude/lab-small-screens-34` (small screens and keyboards) | aa26c7fd7 |
| none | `claude/lab-reader35-lane2` (lane 2: a reader of batch thirty-four, with claude/lab-reader34-lane2 and claude/lab-memory) | 87def3f4e |
| none | `claude/lab-batch35` (this state) | 3ef316763 |

Rows whose commit changes:

| Pull request | Branch | Before | Now |
| --- | --- | --- | --- |
| #144 | `claude/restore-entry-screens` | bd80ce62d | ed916a9f4 |
| #190 | `claude/clearer-tasks` | 0e3ace568 | 772b2fe00 |
| #298 | `claude/merge-dynamic-screens` | 287fe68f0 | fef993572 |
| #302 | `claude/restore-version` | dd63da343 | 891b7e5fc |
| #343 | `claude/special-letters` | cc6d8fd22 | 17ce3050e |
| #351 | `claude/keyboard-only` | 0756965ae | 4b04a7ee1 |
| #355 | `claude/add-words-two-windows` | 6237db31d | 4da0190c2 |
| #380 | `claude/history-of-meanings` | 86c342774 | 15b9ed395 |
| #349 | `claude/collect-from-word-list` | 1a6de69a6 | a3075ceff |
| #406 | `claude/restore-meaning` | 49668065c | 1effa6c04 |
| #412 | `claude/screen-reader-names` | 27d3272e7 | a83e0d37a |

#407: its row says "put onto the newer code by lane 2". The same now for 1bfaae866, through `claude/lab-reader35-lane2` 87def3f4e.
#365, #373, #374, #375: their row names `claude/word-list-only`; it is at 1e0bdf90c now, merged here with file changes (0616b1aaa of #374 is in it).
#268: 6fb5369d0 of `claude/merge-4-screens` is recorded as merged without file changes; 613e373ff has the same in the form of the history here.
Regenerate with `python3 /tmp/run/b35-gen.py` (reads /tmp/run/cur35.md).
