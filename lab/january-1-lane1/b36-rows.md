Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| #425 | `claude/folder-download-faster` (the code is here as e5f4682dd and f8850c03f) | 01c454b6f |
| #426 | `claude/same-order-everywhere` (the code is here as 2824f0e26, with the parts of #202 and #284) | 3754ef475 |
| #427 | `claude/drafts-survive-kill` (the code is here through `claude/lab-durable-drafts`, eb2506635) | 60c195b48 |
| none | `claude/lab-addwords-design` (the page for adding words, compared with a design made before reading it) | 496012377 |
| none | `claude/lab-small36` (tasks and letters on a phone, and a change of user on the open page) | dc16608e4 |
| none | `claude/lab-durable-drafts` (drafts that survive a killed app) | eb2506635 |
| none | `claude/lab-open-faults` (lane 2: faults that nobody had picked up; without 46aa4e08c) | a1bfbc4c4 |
| none | `claude/lab-bigproject` (faults found with a big project) | 125981686 |
| none | `claude/lab-batch36` (this state) | 125981686 |

Rows whose commit changes:

| Pull request | Branch | Before | Now |
| --- | --- | --- | --- |
| #167 | `claude/drafts-in-dialogs` | df3dd223e | 6784a2c92 |
| #199 | `claude/missed-events` | a0e260541 | e7485006a |
| #316 | `claude/lab-add-words-on-everything` | 80b5883d0 | 2dbd0ed81 |
| #331 | `claude/start-without-fieldworks` | 2eb459906 | b271976c7 |
| #343 | `claude/special-letters` | 17ce3050e | 58d34e712 |
| #349 | `claude/collect-from-word-list` | a3075ceff | 9243b86a5 |
| #355 | `claude/add-words-two-windows` | 4da0190c2 | 45ce16347 |
| #373 | `claude/add-words-late-answers` | 4fa632590 | 785c3e913 |
| #412 | `claude/screen-reader-names` | a83e0d37a | 7f59647fc |

#365, #373, #374, #375: their shared row names `claude/word-list-only`; here it is at 03cded3d0, with #374 at 2df4065a0 and #373 at 785c3e913, all merged with their file changes.
#202 (364e279da), #284 (75349187b): their new commits hold parts of 2824f0e26, which is here; the commits themselves aren't.
Regenerate with `python3 /tmp/run/b36-gen.py` (reads /tmp/run/cur36.md).
