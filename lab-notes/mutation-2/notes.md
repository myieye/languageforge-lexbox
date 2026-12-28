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

# Third session (December 28)
Worktree wt-mut2 was gone and was made again. claude/everything 52062316f is merged into claude/sync-mutation-tests-2.

## Method, better than before
- `hand/area2.py`, `area3.py` (made by `genchanges.py`: a lost field for every assignment, plus `area3-hand.py`), `area4.py`; `hand.py` now plants all seven lists for one build.
  A mutant can also be switched while the process runs: `AppContext.SetData("MUT", id)`.
- **Compare instead of test**, `ThrowawayMergeDiffTests.cs.txt`: a small simulation runs the real, pure merge code (`WithEditedTexts`, `ApplyTo`) on random edits and merges of
  both sides, once plain and once per mutant, and keeps the shortest history that differs and what is lost. 16,000 histories in 100 s decided about 100 survivors.
  The same simulation without mutants asks whether a text is lost, 600,000 histories in 45 s. That found the fault below. `undo-diff.py.txt` adds the same to `RandomMergeTests`, for the plan of an undo.
- `cov3.py`, `run3.py`: coverage and runs over both test projects. `InProc.cs.txt`: many mutants in one process, no start of a test host for each.

## Fault found
**A first text written in Lite was lost when FieldWorks merged another word into that one** (belongs to #256, own commit f055dbddb).
B has no note. Somebody in FieldWorks merges A into B, so B gets A's note; meanwhile somebody writes B's first note in Lite. The sync replaced that one in both projects.
The same for literal meanings, glosses, definitions and custom texts. Lite's own merges already kept both. Now both are kept: "note of B; note of A".
In the simulation, 20,322 of 668,917 histories lost such a text before the fix, and 1,427 of 687,774 after it (another random number of histories, same weights).
What is left: both sides wrote a *new* text for the same place, one of them in a word that the same side then merged. FieldWorks wins there, as for any text that both changed.
Changing that would need the texts of the merged words at the time of the merge. Left as it is.

## Verdicts on the survivors of round two
Correction: 90045 is the *types* of a repeated variant link, not its comment. The comment had a test.

| Mutant | Reachable | Verdict |
|---|---|---|
| 90045 | yes | FieldWorks changes the type of the link that goes: lost. Test |
| 90068, 90070 (and 90069, 90071, 90100 to 90103) | yes | only repeats a text, 0 losses in 379 histories that differ. Dismissed |
| 91030, 91037 | no | no difference in 16,385 histories: it needs a text that differs from FieldWorks', and there both are the same one. Dismissed |
| 90020 | yes | a word without a headword taken for merged. Test |
| 91045, 91046, 91047, 91053 | yes | what FieldWorks deletes after Lite merged something empty into it: comes back, or takes the merged one along. Tests |
| 91084, 96042 | yes | a sync that only repeats a merge says that nothing changed, so FwHeadless sends nothing. Test |
| 92039 | yes | a meaning combined into one of its own variant's: the link stays, hidden. Test |
| 92052 | yes | two meanings combined into a third: type and comment of the second link lost. Test |
| 93006, 93007 | yes | undo after a second merge: the comment or example of a meaning stays in the other word. Test |
| 93016 | yes | undo leaves a publication that a deleted word had too. Test |
| 93060 | yes | undo doesn't bring back a variant link that a second merge dropped. Test |
| 93010, 93012, 93025 | not found | no difference in 609 random histories with undos; what they'd leave out is explained by a recorded gift (`GetGivenIds`) anyway. Dismissed |
| 93047 | yes | moves a comment to where it is. Dismissed |
| 90036, 90038, 90039, 90047, 90048 | yes | the CRDT follows merges and refuses links to itself, whatever it is given. Dismissed |
| 90041 | yes | order of a joined comment. Dismissed |
| 91013, 91044, 91079, 92044, 92051 | yes | a second create, a link to something deleted, or the change does the same check. Dismissed |
| 91085, 96041, 96051 | yes | counts of changes that come with others. Dismissed |
| 91086 | only when liblcm refuses a merge of meanings only | still no test |
| 91090, 92054, 92062 | not decided | homograph numbers, and recordings as the comment of a variant link |

## CrdtRepairs and UnresolvedMedia (79 planted)
| Planted mistake | Loss | Test |
|---|---|---|
| 94006 | one deleted example keeps all later ones from getting their translation ids | CrdtRepairTests |
| 94017, 94022, 94026 | a translation twice; a deleted one comes back; two equal ones get the same id | same |
| 94031 | after a word that is new to FieldWorks, recordings of later words count as changes | UnresolvedMediaSyncTests |
| 94047, 94049, 94051 | a recording in a custom field: gone in Lite, or the text beside it gone in FieldWorks | same |
| 94050 | an old snapshot lets an unsent recording win over FieldWorks' text | same |
| 94066 | a formatted text in an audio writing system stops every sync | same |
| 96055 | the old recording goes from FieldWorks before the one chosen in a merge has arrived | same |

Dismissed: 94010 (a number for the log), 94040 (FieldWorks can't take the file from a picture), 94043 (shortcut), 94053, 94054, 94059 (same result), 94064 (empty texts are never stored).

## Change types (353 planted, made by genchanges.py)
The largest gap: nothing noticed when a comment lost its status or times, a view its base or languages, or a new meaning its part of speech or pictures on the other device.
`FieldsOfChangesTests` sends each object to a second device and compares every field; a field that is added to these models needs a value there, or the test fails.
| Planted mistake | Loss | Test |
|---|---|---|
| 95036 | a comment on a deleted thread stays | ChangesFromTwoDevicesTests |
| 95154, 95158 | of two pictures without an id one is lost; a picture that both devices added is there twice, and FieldWorks can't have an object twice | same |
| 95244, 95246, 95247, 95268 | links from or to something deleted or unknown stay | same |
| 95286, 95287, 95288, 95314 | removing one type, publication or domain removes all or none | same |
| 95307, 95309, 95311, 95313 | what was moved is at the wrong place, or stays in something deleted | same |
| 95345, 95348 | a part of speech can't be taken away | same |
| 95353 | order of patched pictures | same |
| 95305 | a patch with an index in its path | JsonPatchChangeTests |
| 95238, 95263, 95266 | a link that somebody adds from or to a word that was merged meanwhile is lost | MergeChangesTests |

Dismissed: 95127, 95128 (each makes up for the other), 95097 (ids of morph types are fixed), 95147 (computed again), 95198 (never null), 95250 to 95253 (the loop check for links of old apps),
95256, 95259, 95281 (headwords are read anew), 95264, 95283, 95299 (same result), 95271 (another condition catches it), 95277, 95327 (a copy), 95308, 95312 (only the time of an earlier delete), 95344, 95346, 95349 (the object is read by its id).
No test: 95282 (a link follows a deleted meaning), 95241 (an old app links to a meaning that was combined into one of another word), 95330 (the same meaning twice in a reversal entry), 95340 (a deleted main publication).

## Sync service (79 planted, without StopAutoSave, beforeSave and the swaps, which other lanes own)
Tests for: 96002 (custom fields aren't read unless the sync asks), 96035 (count of an import), 96042 (count of a merge made in FieldWorks), 96055, 96074 and 96075 (a hidden default language of glosses becomes the default again).
Dismissed: 96014, 96017, 96045, 96046, 96079 (same result), 96015, 96041, 96051 (counts that come with others), 96012 (the sync's own move also moves the links; the method has tests in LcmCrdt).
No test here: 96003, 96004 (snapshot and import don't match), 96005, 96016 (a server that needs an update; backend/Testing has UnreadableChangeTests, not run with these mutants), 96009, 96010 (the validation around both APIs is there),
96063, 96066 (several variant links added on both sides, only the first is looked at), 96070, 96072 (an unknown type on a link of the main word), 96024 (a code that differs in capitals and has settings). Also open: 96032 (an old analysis code that FieldWorks removed). 96022 is dismissed: the same code can't be both missing and found.

## Counts
"Caught" always means a named test that failed; a timeout or a run that ended without one never counts.
| Area | Planted | Caught now | Open (each named above) |
|---|---|---|---|
| CrdtRepairs, UnresolvedMedia | 79 | 72 | 7 |
| Change types | 353 | 325 | 28 |
| Sync service | 79 | 57 | 22 |

Most survivors ran against the test classes about their file, not against every test that reaches them, so some may be caught elsewhere.
The kernel killed one process at 01:03 UTC, most likely the in-process run of the change types, which grows to several GB. All its results name a failed test.

## Not run
95342 (SetOrderChange, only against ListOrderTests and PublicationsTests), 96016; the parts of the sync service that #180, #259 and the swaps change; the random and exhaustive tests against any mutant.
The survivors 90074 to 90078 and 90109 to 90132 were compared in the simulation, but custom fields aren't in it: 90073 to 90077 and 90132 are still open.

## CI
52c5ae1c3: Fork API green; Fork FwLite red only in three viewer UI jobs (`variants.test.ts:563`, `add-meaning-to-existing.test.ts:82`). The branch changes nothing in the viewer.
claude/everything at 52062316f, which it is based on, fails in two of the same jobs, and is green at 9c1c60528.
a05bb7f70, the final head: Fork API 52199547703 and Fork FwLite 52199549949, started and not finished when this was written.
