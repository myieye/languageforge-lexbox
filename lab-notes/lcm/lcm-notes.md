# Notes: behave like LibLCM

- PR #287, branch claude/senses-without-pos-get-msa (585371cc1), on claude/moved-sense-keeps-form (#243).
- Combined branch: merge claude/senses-without-pos-get-msa-in-everything (dc26601c), which has the sync checks' new expectations. CI run 52342582364 on it was started by hand; read its "Sync checks" job. The run before (52337362160, 126be4f1) failed 28 sync checks, all for missing expectations, and LcmCrdt.Tests CommentTests.MarkAllCommentsRead_LeavesACommentThatArrivesMeanwhile (no code of this change; cause not looked into). Both simulator jobs passed there.
- Of the 28, 15 pass locally after the fix. The other 13 were not rerun locally: LateEditsTests.SentByTheOldApp and SentWithNewerEdits, the replay pair.
- ReplayKnownFailures still lists 6ec6a25d6087 for MoStemMsa.PartOfSpeech. That pair isn't in a normal run, so it may be out of date.
- Triage: lcm-triage.md. Probe for components: lcm-probe.cs.txt.

## December 28: four pull requests from the triage

| Triage item | Pull request | Base |
| --- | --- | --- |
| Component inserted anywhere but last | #289 | #165 |
| First component of a word (B5) | #290 | #193 |
| Morph type "Unknown" (B3) | #291 | develop |
| Sense beside a derivation step (found on the way, 2) | #292 | #287 |

- **Homograph numbers of words without a type** (for the dynamic changes work): liblcm counts such a word in every group when a word is created, and as a stem when one is changed or deleted. Its numbers then depend on the order. The measured table is in #291.
- **B7:** #289 puts an added component into its neighbour's reference, also at the end of it.
- **When merging into the combined branch:** #289 conflicts in `InsertComplexFormComponent` (keep the loop check there). `ComplexFormTests.FirstComponent_AddedInFwLite` needs a new expectation, because it uses the API without the wrapper. Look at `HiddenNeighbourTests.ComponentAddedBesideTwoComplexFormReferences` again.
- **Still open:** merging two words when one has a derivation step probably throws in liblcm (`MergeObject`), from code only. Infix positions, circumfix parts and the rest of the triage are untouched.
- #87 and #88 have nothing left to take, except stem to affix, which stays blocked.
