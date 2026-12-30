**Added in the twenty-third batch** (the reviewed mark, reversal lookup, subsenses, the list of a custom field, live updates of older changes). **Model versions:** #314 needs none, both changes stay in 5; the reviewed mark is 7, subsenses 8. **Migrations,** in this order at the end: `AddReviewMark`, `AddCustomFieldTargets` (made again, same name), `AddParentSenseId` (made again as 20261229233000, because its own time lies before `AddReviewMark`):

| Pair | Change |
| --- | --- |
| #304 and #288, #285, #282 to #284, #202, #233 | The rule for what needs another check knows merges and their undo, moved and merged links, variants and custom texts. A reversal entry or the definition of a custom field changes no word. `WhatTouchesAWordTests` fails for a change type that nobody decided about |
| #309 and #133, #301, #162 | An open word with typing that isn't saved, going on by word in gloss order, and what a filter hides, see `claude/lab-reviewed-on-everything` |
| #308 and #304 | A parent that comes from FieldWorks counts as a change of the word, like a new order. The rule can later count less, but not more. **So the first sync after the update, which fills in the parents, asks for another check of reviewed words with subsenses** |
| #310 and #288 | An entry of the index leads to the meaning that its meaning was merged into. The link itself only changes when FieldWorks has made the same merge, and until then the entry said "No linked words". **No conflict shown** |
| #310 and #162 | Choosing another language while a word is open brought the old language back, because clearing the word went back in the history. `MasterDetailView` has `clear()` for that. **No conflict shown,** a Playwright test of #310 fails |
| #308 and #135 | The links in the dictionary preview use the place of the meaning, the text shows its number (1.1). The preview numbers what the view hides, too |
| #308 and #299, #302, #288, #143 | `ParentSenseId` is listed with its reason in the tests for references, restoring and merging |
| #308 and #296 | The API refuses the id of a deleted meaning, so the test of a restored parent writes what a restore writes |
| #314 and #299, #288 | The same for `ListId`, which is a list in FieldWorks and no object here |
| #320 and #288 | A change that arrives for a word or meaning that was merged here later goes along with the merge, so the word it is in now has to be announced too (`ChangedAgainHere` in `SyncResultsProcessor`). **No conflict shown;** whichever is merged second needs it |
| #320 and #282 | In that class `ChangedAgainHere` goes before the filter that leaves out comments |
| #320 and #310 | A change of a reversal entry is found by its change, not by its snapshot, so an older one is announced as well |

**Also met here for the first time, tested, nothing to change:** words with subsenses merged in FW Lite (also into a subsense, and undone after the sync) or in FieldWorks, where both sides end with the same tree and the next sync is empty; a word with subsenses deleted and restored; a subsense opened from the list in gloss order; a moved meaning in the index; a definition whose label or list changes, and marks; older marks, comments and merges in live updates; an open word that a FieldWorks sync changes. By reading only: custom texts on a subsense, a variant of a subsense (its number is a text now), Add words, custom views with a field that got another list.

**Known limits of subsenses with the rest:** after a merge in FW Lite, the subsenses of the meaning that was merged away show at the top level until the next FieldWorks sync. A word that was deleted in FieldWorks too comes back without its tree
