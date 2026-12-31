# batch29: claude/lab-batch29-lane2, from claude/everything 61408af01
| Merge | What | Git's conflicts |
|---|---|---|
| b612a3865 | claude/lab-readsteps ccfceff68 (#393-#396, #401, #402) | none |
| e05589993 | claude/lab-field-filter 39c57a90e (#397, #398, #192's fix) | none |
| 3b2754a81 | claude/filter-by-more-fields 3683101b4 (#397): my fix, see below | none |

| Pair | Solution |
|---|---|
| Notes in the index + the migrations of claude/everything | 20261230212754 is still the last one: everything got none after 0937bfb64. Not recreated. `has-pending-model-changes`: none |
| List by gloss (SearchSenseRows) + notes | Has the clause already (made on lab-field-filter); tried with the real backend |
| #396 (large text) + #397 (long names of "is empty") | The choice and the button were cut off at 200%, 320/360 px. Fixed in #397, with a test |

Silent losses: per file, the count of every line in both parents and the base against the merge: nothing lost.
Later merges, no conflicts: 806f0d738 (new search order; same lines as its own diff), d86a18758 + demo commit (whole words, see below), 1b221702e (#401's test, WebKit). Final head 516e0e86b. CI: Fork FwLite 52868733592, Fork UI 52868736717.

## Search order, independent reading
- Odd: "heat" before "to eat", "goat" before "to go". A match inside another word now counts as 5 letters longer (#125 a76a66179, merged up to #126 #127 #162 #321 #397 #398 #192 and lab-field-filter). All wanted orders of the table still hold.
- Left: "run, walk" before "to run". An exact gloss in any language counts the same ("main": the French "main" before the English "main road").
- Stable: pages of 7 = one list; live insert lands in its place. Ties end with homograph number and id.
- Speed, 20,000 words, debug, min/median ms, everything -> batch29 (whole-word rule in): "a" 158/205 -> 185/337 (scattered), "z" 130/158 -> 169/179, "ka" 126/130 -> 162/172, "kam" 30/46 -> 31/32, "nya" 141/145 -> 168/175. FieldWorks "a" 150/173 -> 190/194.
## Findings
- An app at 0937bfb64 that opens an upgraded project and edits a note leaves the old note in the index, also after the next upgrade. Fixed in #192 since (230881b90), so only test builds between have it. "Rebuild" not tried.
- Large text: the title of an open word shows one letter at 360 px/200%; a long filter name above the list loses "is empty / is not empty". Not fixed.
- Trap: i18n:extract rewrites the .po files, vite reloads, running Playwright tests fail.
