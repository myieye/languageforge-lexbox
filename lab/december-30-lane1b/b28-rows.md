Rows to add to the table of #149 (behind #389 and the lab branches of batch twenty-seven):

| Pull request | Branch | Commit |
| --- | --- | --- |
| #366 | `claude/right-to-left-text` | 8c4773957 |
| #373 | `claude/add-words-late-answers` (what it says is here through the lab branches; its own commits aren't, because it is cut to one page) | e8be707ec |
| #390 | `claude/typed-while-word-is-saved` | 3c7633876 |
| #392 | `claude/typed-while-meaning-is-added` (here as 078c9a56c, with the merge screens) | e002bcbfe |
| none | `claude/lab-batch28-parts` (the readers' and testers' fixes: #143, #260, #366, #370, #380) | d15ca4fa9 |
| none | `claude/lab-webkit27` (three tests that were red in WebKit) | 5848c0b1a |
| none | `claude/lab-ci-split` (a job for the tests of the sync) | e4f17ade0 |
| none | `claude/lab-tryout-27` (try-out with whole tasks, #133, #167, #185) | 05948edfb |
| none | `claude/lab-finds27` (#167, #185, #316, #349, #355, #384) | dcad6dd8f |
| none | `claude/lab-batch28-lane3` (#180, #390, #392) | 7d7132ba7 |
| none | `claude/lab-reader-tryout27` (#167, #251, #373) | 409788780 |
| none | `claude/lab-batch28` (this state) | fd62cb825 |

Rows whose commit changes:

| Pull request | Branch | Old | New |
| --- | --- | --- | --- |
| #133 | `claude/save-path` | ed88ecb63 | e08745f4a |
| #143 | `claude/restore-entry` | 78d969a04 | 46fcba671 |
| #167 | `claude/drafts-in-dialogs` | 3a5f9f4db | dfce1c201 |
| #180 | `claude/atomic-sync-3-merge-in-fork` | b11171f67 | 4d2322862 |
| #185 | `claude/changed-by-others` | f14cb65cc | d3adad45b |
| #204 | `claude/duplicates-button-webkit` | 7f67f474e | f8a126812 |
| #251 | `claude/audio-in-fields` | bd9d7deb8 | 34536c0de |
| #260 | `claude/unique-sort-positions` | 9b432f877 | 98ae64c45 |
| #277 | `claude/edit-keeps-its-start` | ba254f21e | 58468d2be |
| #284 | `claude/variants-dynamic` | b6afc65aa | 259cbca5f |
| #285 | `claude/variants-dynamic-screens` | 6f37148f2 | 9fd63b0b4 |
| #295 | `claude/same-edit-every-write` | 7092d33fd | 50053b225 |
| #316 | `claude/lab-add-words-on-everything` | 7a8516a20 | b89aae9ad |
| #349 | `claude/collect-from-word-list` | 3e7b24d42 | a36146c99 |
| #355 | `claude/add-words-two-windows` | aaa22cd02 | a6834c03f |
| #361 | `claude/word-shown-as` | 7b9730f36 | 9f43aab7c |
| #370 | `claude/first-stays-first` | 3ffb37634 | 8fe176839 |
| #380 | `claude/history-of-meanings` | d4ec076c9 | ed4b0c669 |
| #384 | `claude/small-faults-of-tryout` | a6fb4cb3d | 155ebc3f0 |
| #389 | `claude/merges-for-older-apps` | 5cb28db29 | 7c8729c6c |
