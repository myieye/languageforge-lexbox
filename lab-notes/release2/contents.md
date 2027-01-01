# What release 2 holds

State of January 1, 2027. One branch, `claude/lab-release2-together`, on top of release 1 (`claude/lab-groundwork-together`, 61e5da092). Nothing here is merged anywhere else. Solved after `claude/lab-batch38` (9b1c1a336), the combined branch with everything.

## In, in the order they were merged
| | Pull request | Why it is needed |
| --- | --- | --- |
| 0 | Harmony as on the combined branch | Dynamic changes, lookups by type, a push in parts, the log cleared after an upgrade. One library release; not cut down. It holds the write transactions of #356, which nothing here uses |
| 1 | #133 | The screens of merging and custom fields save through it |
| 2 | #243, with #111, #171 and #189 | Merging must not break the grammatical info or the texts of other words. Never without #171 |
| 3 | #281, with #109 and #217 | Reactions: everything of version 4 stands on them |
| 4 | #283, with #154 | Links follow their meaning |
| 5 | #305 | A recording's address never becomes a word's name |
| 6 | #284, #285, with #168 and #177 | Variants: stored, synced, shown |
| 7 | #288 | Merging: stored, and repeated in FieldWorks |
| 8 | #319, #342, #357 | Without them a merge loses grammatical info in texts, or a refused merge isn't told |
| 9 | #389 | **Has to go out together with #288.** Older apps get merges from FieldWorks as moves and a delete. Its setting stays off |
| 10 | #391 | With that setting off it keeps what was typed in a word that FieldWorks merges. Its code is woven into #288's in the combined branch. If the setting is turned on in the same release, leave it out |
| 11 | #293 | Homograph numbers in the replay. Belongs to version 4, so it can't come later |
| 12 | #298, with #388, #392, #417 | The screens, and three ways in which they lost text |
| 13 | #362 | Without it links make renaming slow in large projects |
| 14 | #407 | Late edits in merged words. Version 4 says that apps do this, so it can't come later |
| 15 | #202, #203, #222, #314, #303 | Custom fields: stored, synced, shown |
| 16 | #219, #233, #310 | Reversal entries: read, synced, shown |

Older states of #134, #135, #139, #157, #174, #191, #206, #242, #277, #303, #316 and #334 came along, because the branches above hold them. Nothing was added to them.

**Merging in Lite projects stays off:** `OfferMergingInCrdtProjects` in `FwLiteConfig.cs`. Merging in FieldWorks projects is offered.

## Out
| Pull request | Why |
| --- | --- |
| #321, #325, #397, #398 | Finding words by custom fields and restoring their old texts. Custom fields work without it. #321 brings a migration of the search table |
| #195, #226 | Only what is shown: the part of speech on variant links, and the new number of the first homograph at once |
| #143, #144, #380, #406 | Restoring words, meanings and versions. The undo of a merge doesn't need them |
| #167, #399, #427 | Drafts, and a save that is refused when somebody else changed the same text |
| #259, #272 | The note about the lexeme form is stored for good. It needs its own decision |
| #356 | Saving whole or not at all. Here a merge and its late edits are still one commit each, but reading before them isn't locked |
| #385 | A meaning moved into a deleted word. A fault of today's version too, independent of this release |
| #304, #308, #334, #340 and all of model versions 7 to 10 | Release 3 |
| #366, #328 | Direction of texts, allomorphs. Cut out of the merge screen |

## Numbers that stay forever
- **Model versions 4, 5 and 6 are the same as on the combined branch**, number by number and type by type (`DataModelSnapshotTests.VerifyModelVersions`).
- **Stored formats:** the lists of changes and objects are those of the combined branch without release 3's.
- **Migrations:** the same names and contents as there. No pending model change. Two of later releases are dated before the last ones of this release: `20261223221828_AddExamplesToEntrySearchTable` and `20261229205248_AddReviewMark`. Entity Framework applies what is missing whatever its date, but **give them new dates before they are released**, and run `dotnet ef migrations has-pending-model-changes` then.

## The joining pieces
`git log --grep '^\[joins'` lists them. Each says which pull requests it joins. Conflicts that are only text are solved in the merges.

**Different from the combined branch on purpose:** without #308 the sync keeps `MergeSync.PlaceSubsensesOfMerged`, which that branch has replaced. Nobody has tested it together with custom fields and reversal entries before.

## Checking by content
`python3 lab-notes/release2/compare.py origin/claude/lab-groundwork-together HEAD origin/claude/lab-batch38 lab-notes/release2/pull-requests.tsv`
It follows every line that only the combined branch has to the pull request it is from. `#n` is out. Read `LOST` and `JOIN`: a line that should be here, and one that no pull request has. It found four losses, now cured. Files that only the combined branch has aren't listed, and neither are saved test data, translations and generated types.

## Tested here
The tests, FwLiteWeb, FwHeadless and `backend/Testing` build; the MAUI app was not built here. svelte-check has no errors, and the 1,105 unit tests of the viewer pass. 610 tests of the sync (merging, custom fields, reversal entries, variants, homographs) and the tests of stored formats and migrations pass. Every test of the pull requests above is here, except 19 that a later one of them renamed or replaced. The rest is left to CI.

## Still to do
1. Read CI of the branch, and the browser tests of the viewer, which weren't run here.
2. Read the rest of `JOIN` in the viewer. About 1,340 lines there are on no pull request; those about merging with custom fields were taken over, the others were sorted by the titles of their commits only. First: 4daa03d9 (names of link buttons), 08c66734 (layout of the reversal page), cc41b719 (waiting for the custom fields), 80bc41fb (the Edit word dialog after a merge).
3. In the sync results, 20746451 and 1aead441 say which words changed after late edits and with new custom fields. Here it is done as on #407 and #303.
4. The random histories, killed syncs and mixed versions that release 1 went through, above all with the subsenses of merged meanings.
5. The user guide was merged, not read again. It may mention something that is out.
