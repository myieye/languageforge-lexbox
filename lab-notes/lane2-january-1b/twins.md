# Twins: the same random edits in a FieldWorks project and in an FwLite project

Branch claude/lab-twins, from claude/lab-batch39. Code: `backend/FwLite/SyncChecks/Twins`; the README of SyncChecks explains the steps and how to run it. `PlanShrinker` and `PlanResult` moved from the simulator to `Checks`, so both share them.

## State

- Words, meanings, examples, moves, links, variants, types, publications, domains, parts of speech, merges and searches are in. So are fixed plans, and 25 random plans with new seeds in each run.
- At the end of each plan the lists are compared too. One plan in five also rebuilds the snapshots (too slow for each).
- **Not in yet:** writing systems, pictures, custom fields, allomorphs, reversal entries, adding and removing translations, glosses table, letters, undo of a merge (only FwLite has it), closing and opening both projects, and "an edit and its undo leave no trace".

## Speed

About 80 steps a second with 3 projects side by side, 30 to 40 for each: 15,680 steps took 3.3 minutes (Release). The aim of hundreds isn't reached. Of 37 ms a step, FwLite needs 19 to edit, 9 to read everything and 5 to search. FieldWorks needs 2 altogether.

- The time in FwLite is spread over Harmony, EF, linq2db and SQLite's preparing of statements. No single place takes more than about 8%.
- Resetting costs 0.3 ms a step: liblcm undoes everything, and SQLite's backup restores the database.
- What helped: taking the 1,800 semantic domains out of the project (most of "end" and of every step that changes a list), and rebuilding snapshots for one plan in five.
- liblcm can't undo a merge, so the project is read again after it, about a second.
- **A trap:** liblcm remembers which words are homographs in spite of an undo. So a failure only counts if it also happens in a project that was just opened.

## Proof with bugs put back

`rich-text-not-cleared.patch` and `formatting-not-synced.patch` from `Exam`, both at once, together with `2304.patch`:

- The first was found by random plans: 5 of the first 120, and over 100 of 401 with only words, meanings and examples.
- The second was found by the fixed plan "Only the formatting changed", which fails with it and passes without it. Both sides lose the edit in the same way, so it takes the check that a typed text is there. Random plans weren't shown to find it: another fault of the test had the same name in that run.
- `2304.patch` wasn't found. It only shows when a sync repeats an edit.

## Allowed differences, all proposed, none judged by somebody else

1. A link to a word without any text has no headword in FwLite, and "(Unknown)" in FieldWorks.
2. The order of the semantic domains of a meaning. FieldWorks keeps them as a collection without an order.
3. `find` isn't compared once a word has an allomorph. FieldWorks searches those, FwLite doesn't have them. A merge makes one.
4. When both refuse, only the kind of reason is compared (invalid, not found, or the name of the exception).

Left out of random plans, because they always fail: a formatted text with an empty last piece, an empty reference, a patch with an empty text. Rare: a non-breaking space or a direction mark in a headword.

@FINDINGS@

## Next

1. Run more seeds (`1-5000`), all kinds and a few kinds at a time.
2. Add the kinds above. Writing systems can't be undone by liblcm (not undoable edits), so set `CannotBeUndone` for them.
3. Put `Test:` lines into exam patches for a plan, so that the exam proves the twins too.
