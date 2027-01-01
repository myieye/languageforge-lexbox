# Random edits in FieldWorks, with LibLCM alone

Branch claude/lab-random-lcm, from claude/lab-twin-fixes. Code: `backend/FwLite/SyncChecks/RandomFlex`. The README of SyncChecks has the steps and how to run it.

## State

- Every field of the lexicon has a mark: 32 synced, 29 known gaps, 558 kept untouched (`flex-fields.tsv`). 289 of the 619 had none in `FwLiteSupport`, among them those of semantic domains and of complex form and variant types, which sync does write. They are listed now, as backlog: replay still doesn't demand their changes, only the comparison of both sides does.
- Steps for every class and field, edits as the screens make them, writing systems, undo and redo. Plans draw 3 to 8 kinds.
- Half of the plans have FwLite edits between two syncs: in other words, or in the same ones.
- `SomeRandomPlans` runs 10 new seeds in each CI run.

## Speed

Two syncs a second with 3 at a time on a busy machine: 401 plans, 9,338 steps and 2,008 syncs in 16 minutes. A plan gets its own workspace with copies of both projects, which costs 0.1 s, so no reset is needed and no state can leak. The semantic domains of the template are left out. The import is compared in one plan of five. Shortening takes 2 to 5 minutes for each cause.

## Proof

Put back together, 80 plans: `definition-not-synced.patch` was found by 21 of them and shortened to one edit. `formatting-not-synced.patch` was found by 1 (a reference of which only the writing system changed), and has a fixed plan. `2577.patch` no longer applies to this code, so it wasn't tried, and the exam needs a new version of it.

## Coverage

Seeds 100-500 (before FwLite edits) and 5000-5349: 751 plans, 17,871 steps, 3,786 syncs. 472 and 459 kinds of edits (a field and what was done), and 768 and 810 pairs of them in one word between two syncs. The output of a run lists each. Rare or missing: `LexEntryRef` and `CmPicture` moved, `CmTranslation` moved, publications created, writing systems reordered together with other edits.

## Findings, most harmful first

All verdicts are proposed. Each has a fixed plan in `FlexPlans`, except where it says so.

1. **The part of speech of a derivation step is changed in FieldWorks.** LibLCM alone, no sync: the old grammatical info is deleted, but the word still lists it in the file. Reading that list after opening throws `KeyNotFoundException` in LibLCM. A fault of LibLCM. 9 of 350 plans, always the same kind of grammatical info as far as shortened. The same edit made in FwLite and synced leaves no such reference, and neither does a move of that meaning. But one plan (seed 5187) had it after a sync that carried over a move from FwLite. Shortening it led to another difference, so **that is open, and could be a fault of ours**.
2. **A merge makes two words components of each other** (e1 has component e2, e3 has component e1, e3 is merged into e2). FieldWorks keeps both links. FwLite never has a loop, so the sync deletes one in FieldWorks. Ours, or meant: FieldWorks forbids loops on its screens, and breaks them when it updates a project. But the sync takes away what a user entered.
3. **A meaning is moved to another word in FwLite, and at the same time another meaning becomes its subsense in FieldWorks.** The subsense is kept, but not below it. Ours, a limit of showing subsenses as meanings.
4. **Complex form types put in another order** in FieldWorks: FwLite appends. Ours, small.
5. **A gloss of one space in FwLite** reaches FieldWorks' memory and is gone after reopening. Ours, small.
6. **Not explained yet, no plan in the tests:** a sync logs an SQL error and goes on. `in untidy; variant LexEntry25 of LexEntry43 LexEntryType11; variant LexEntry30 of LexEntry5 LexEntryType11; sync`. 2 of 350 plans. Both sides were equal in the shortened plan. Before the FwLite edits were added, it also came together with wrong headwords of variants (5 of 401), which were not shortened.
7. **A move in FwLite clears a reference in the grammar area:** `in full; lite move LexSense2 to LexEntry6; sync` empties `MoStemName.DefaultAffix`, because it pointed at the old grammatical info, which is deleted. LibLCM probably does the same, not compared.
8. **Words merged into one that FwLite deletes at the same time:** `in full; merge LexEntry4 into LexEntry13; merge LexEntry13 into LexEntry5; lite delete LexEntry5; sync`. The delete wins, so what the other two words had goes with it, though nobody in FwLite saw it there. The test allows that now, because the word is gone, and only found that the sync reported changes and stored none (`CountMismatch`). Whether this is meant has to be decided.
9. **Seen once each and not shortened:** seed 5194 (`SemanticDomains (order)`, probably a collection without an order), seed 5274 (`Damaged: LexSense.Gloss`, probably a merge as in the corrected fault of the test below). In 100-500: `InvalidCastException` in `FwDataMiniLcmApi`, and a second main publication (`ThrowIfAnotherMainExists`, after `IsProtected` was set by hand, which no screen does).

Faults of the test that looked like lost edits, corrected: a text typed on both sides with an undo after it, a text of a word that was merged, and a custom text in one language.

Hidden writing systems that stay in FwLite are #3204.

## Allowed differences, proposed

1. Order of the translations of an example: a collection in FieldWorks.
2. "(Unknown)" in FieldWorks and nothing in FwLite as the headword of a link to a word without text, as in Twins.
3. With FwLite edits: the number of homographs isn't judged, and after something was deleted in FwLite only typed texts and the equality of both sides are. In a word edited in FwLite, what LibLCM changes along may change (`MayFollow`, grammatical info and its features).
4. Two texts typed in the same place: either may win.

## Next

Explain 6, 8 and seed 5187 first, then more seeds. Seeds from 5000 still make the same plans, those of 100-500 don't. No long run was made after the last corrections of the judge.
