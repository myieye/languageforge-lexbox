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
