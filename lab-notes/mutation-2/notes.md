# Mutation testing of the FieldWorks sync, round two: notes

Branches: claude/lab-mutation-round-2 (this folder, never merge), claude/sync-mutation-tests-2 (tests, cut from claude/everything).
Working folder of the runs: /tmp/x/mut2. Worktrees: wt-mut (clean), wt-mut2 (throwaway, planted mutants).

## What round one's method missed
Stryker's safe mode removes every mutant of a method when one doesn't compile, and calls them all "CompileError". In the merge code
that is more than half: MergedTexts 140 of 245, MergeSync 122 of 249, MergedEntries 55 of 92, CrdtRepairs 30 of 56, CustomFieldsSync 24 of 51.
So these methods look covered and were never tried. `hand/hand.py` plants switchable mutants there (`M.Is(id)`, chosen by the variable MUT):
one build, any number of mutants. The lists are `hand/*.py`.

## Faster runs
`cov.py` finds which tests reach each mutant: M.Is logs each call with its time, and a serial run writes the times of the tests (trx).
`run2.py` then runs only those tests, the rarest first. A mutant takes 15 to 50 s instead of 5 min.
Stryker on LcmCrdt: leave out JsonPatchChange and Create*Change, and the random tests. Every test reaches them, so 711 mutants had not finished after 80 min.
A timeout never counts as caught: repeat it on a quiet machine. At most four busy processes.

## Results (December 27)
| Area | Mutants run | Red | What survived |
|---|---|---|---|
| MergeSync, MergedEntries, MergedTexts (hand planted) | 221 | see res2-*.json, resU.json, res2-U2.json | table below |
| CustomFieldsSync (27 Stryker, 9 hand) | 36 | 28 | log lines and shortcuts only |
| CustomFieldDefinitionSync, CustomFieldValuesSync | 7 | 7 | |
| ReversalEntrySync | 52 | 47 | empty calls, and the order of top-level entries, which has no meaning |
| VariantSync, VariantTypeSync | 24 | 19 | the counts (closed), WithOnlyWhatBothHave: only adds a type that is there |
| Merge changes, EntryMerge, EntryMergeUndo, CrdtMergeApi (hand planted) | 126 | see resL2.json, resL3.json, resM.json | table below |

### Fault found
MergeSync.RepeatInCrdt: a word is merged into another one in FieldWorks and a meaning is combined with one that is new there, while Lite
deletes that other word. The combined meaning and its examples were deleted in both projects; the other meanings came back.
The code skipped the new meaning when its entry was gone, so the snapshot never had it, and MergedEntries.ApplyTo left the merge out.
Fixed with a test on claude/sync-mutation-tests-2 (commit "Fix: a meaning combined with a new one ...").

### Gaps closed on claude/sync-mutation-tests-2
| Planted mistake | Loss | Test |
|---|---|---|
| 90027, 90028, 90029, 90031, 90035: ApplyTo without publications, types, components, variants or domains | what FieldWorks changed in a word that Lite merged | MergeSyncRareCasesTests |
| 91008: senses that a killed sync had moved are in the snapshot twice | every later sync fails | same |
| 91016, 91049, 91054, 91055, 91056, 91061 | comments, new meanings, deleted things come back, order | same |
| 90002, 90003, 90007, 90008, 90012, 90014: what counts as a merge | a word is taken as merged or as deleted, wrongly | MergedEntriesTests |
| 23 in MergedTexts | a text is lost or there twice | MergedTextsTests |
| 2796, 2798, 2815: counts of variant links and types | FwHeadless sends nothing to FieldWorks | VariantChangeCountTests |
| 93029, 93043, 93053: undo | a later part of speech, variant link or variant type | MergeChangesTests |

### Survivors without a test
- Same result (checked by reading): 91006, 91007, 91009, 91011, 91013, 91057, 91067, 91076, 91089, 91096, 90013, 90023 to 90026, 90030, 90032,
  90049 to 90052, 90062, 90067, 90080, 90084, 90092, 90096, 90099, 90107, 90108, 92001, 92013, 92032, 92057, 92058, 93031
- Order or a repeated text only: 92012, 92033, 92045, 92061, 93003
- Could matter, rare, no test: 90045 (the comment of a repeated variant link that FieldWorks changed meanwhile), 91030 and 91037 (both sides merged, in
  opposite directions), 90068 and 90070 (both sides merged and wrote the same text), 91086 (liblcm refuses a merge of senses only),
  92039, 92052 (headwords and types of a variant link when a meaning is combined across words), 93010, 93012, 93016, 93060 (undo after several merges).
  90130 and the other survivors in the json files weren't looked at closely.
- Survivors with n < of ran only with a part of the tests that reach them (the rarest first, up to 90 s).

### Not run
- The sync service itself (123 mutants, hand/s-*.ids are made by the snippet in runW.sh; about 2.5 hours), CrdtRepairs, UnresolvedMedia.
- Comments, reversal and custom field changes in LcmCrdt, JsonPatchChange and the change types round one left out: Stryker's run was stopped without a result.
  Use hand.py with cov.py there too, it is about ten times as fast.
