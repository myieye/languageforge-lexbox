# notes-only149 (January 1, 13:43 to about 15:10 UTC)
Branch claude/lab-batch40 from 4f4160096, worktree only149. No CI started.
## Cured, each with a test that failed first
- 3: PassOnPictures, field by field. Table of 64 orders x undo.
- 1: MovedIntoDeleted follows merges by their latest state. 204 cases in LateMoveAfterMergeTests; 561 tests of late moves, merges and taken out parts green. Merge sources are read once by change type, so nothing is loaded for projects without merges.
- 5: worse than reported: with #302 alone the sync stops at every try (create entry: picture exists), without a merge in FieldWorks. New id on restore, DistinctBy in Follow (only reached with RepeatFieldWorksMergesInCrdt off).
- 8: with the merges from CRDT state instead of the swap history, so chains are covered too.
- 7, 4, 6, 12 (second part).
## Known limits
- 12: a joined text (a; b) keeps the undone word's part, as before. A then B undone: what both had stays in the remaining one.
- 12: undoing the second merge after the first leaves a text that both had; extra, not lost.
## Not done: 10, 11, 12 first part (limit to write down), all of 13.
## Scripts: o149-t.sh PROJECT FILTER [worktree] prints failures only.
