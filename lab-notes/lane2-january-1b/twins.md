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

Left out of random plans, because they always fail: a formatted text with an empty last piece, an empty reference, a patch with an empty text, a non-breaking space or a direction mark.

## Findings

About 1,800 plans with 46,000 steps of all kinds (seeds 2000-2600 and 3000-4200), and 8,000 steps with only words, meanings and examples. **No lost or wrong data that a user typed.** What was found, most harmful first. Each has a fixed plan in `TwinPlans` with the shortest steps, and an entry in `TwinKnownFailures`. None is fixed. "Began in" is from reading file names and comments, not from `git bisect`.

| Plan | What each side does | Verdict | Began in | Can users reach it? |
|---|---|---|---|---|
| Link that a merge dropped comes back | Merging a complex form into the word that holds its component drops the link on both sides. When that meaning later moves to a third word, FwLite shows the link again (`DroppedByMerge`, `EntryLinks`), FieldWorks doesn't. | Ours | Merging words | Yes, rarely. What the next sync does with it wasn't tried. |
| Homographs, one without a morph type | A word with morph type "Unknown" and a suffix with the same form: FieldWorks numbers them 1 and 2, FwLite gives no numbers. `HomographGroup.OrderOf` counts "Unknown" as a stem. | Ours | Homograph numbers as dynamic changes | Yes, rarely. A sync should correct it. |
| Word without a morph type merged | The word that stays takes the morph type of the other in FieldWorks (`MergeObject`), and stays "Unknown" in FwLite. | Ours, small | Merging words | Yes |
| Complex form types merged | Another order: `LexEntryMerge` lists the types of the word that is gone first. | Ours, small | Merging words | Yes |
| Non-breaking space at the end of a headword | FwLite shows it in links, FieldWorks trims it, and direction marks too (`LcmHelpers.WhitespaceChars`). | Ours, small | Names of links | Yes, with pasted text. Only how it looks. |
| Semantic domain added twice | FwLite stores a change that changes nothing. | Ours, harmless | Old | Probably not through the screens |
| Reference with an empty text | FwLite stores an empty text. The validator doesn't look at references. | Ours, small | Old | Not checked whether the editor sends one |
| Empty text after the last one | FwLite keeps a formatted piece without text, FieldWorks doesn't. | Ours, small | Old | Not checked |

Also seen: the order of results differs when the search text is empty and results are sorted by relevance. The app shouldn't search for nothing, so random plans no longer do. And most seeds that stopped in the last run (54 of 67) stopped at the domain that is added twice or at another repeated step. Only the domain was shortened, so **other repeated steps that store something may still be hidden there.**

A difference of homograph numbers after two words lost their headword was a fault of the test: see "A trap" above.

## Next

1. Run more seeds (`1-5000`), all kinds and a few kinds at a time.
2. Add the kinds above. Writing systems can't be undone by liblcm (not undoable edits), so set `CannotBeUndone` for them.
3. Put `Test:` lines into exam patches for a plan, so that the exam proves the twins too.
