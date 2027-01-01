# What release 2 holds

The page for the day of the release is [rollout.md](rollout.md).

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
| 15 | #385 | What one side moved out of a deleted word is kept on both. FieldWorks merges a word and FW Lite deletes it: its meanings were gone on both sides. It needs nothing that is out; with #143 out, only a new create counts as bringing something back |
| 16 | #202, #203, #222, #314, #303 | Custom fields: stored, synced, shown |
| 17 | #219, #233, #310 | Reversal entries: read, synced, shown |
| 18 | #408 | Edits, saves and closing of a FieldWorks project wait for each other. Without it, closing a second window on a project broke a save that was running in the first, and the next typing was mixed with the old text. In develop too |
| 19 | #369 | Without it a rare Send/Receive merge stops the sync of a project for good. See below |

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
| #308 | Subsenses follow FieldWorks' tree. See below |
| #304, #334, #340 and all of model versions 7 to 10 | Release 3 |
| #366, #328 | Direction of texts, allomorphs. Cut out of the merge screen |

## Numbers that stay forever
- **Model versions 4, 5 and 6 are the same as on the combined branch**, number by number and type by type (`DataModelSnapshotTests.VerifyModelVersions`).
- **Stored formats:** the lists of changes and objects are those of the combined branch without release 3's.
- **Migrations:** the same names and contents as there. No pending model change.

### Migrations that are dated too early
Entity Framework applies whatever is missing, in the order of the dates, also when something later is there already. So an early date only hurts if a migration needs the schema as it was on that date, or rebuilds a table.

- **Between release 1 and 2 it is the same, and it is safe.** `AddVariants`, `AddCustomFields` and `AddReversalEntries` are dated before `ComponentSenseWithoutForeignKey`, the last one of release 1. They only add tables and columns. `MigrationTests.AProjectOfRelease1_GetsTheSameSchemaAsOneOfDevelop` compares both orders, table by table.
- **Release 3 has to change nothing for it to work, by reading.** `20261223221828_AddExamplesToEntrySearchTable` only replaces the search table, which release 2 doesn't change, and `20261229205248_AddReviewMark` only adds a table and indexes.
- **Do this in release 3:** (1) add a test like the one above, with the six migrations of release 2 as what is there already; (2) keep the order of the four migrations of the search table, because each one creates it anew; (3) if one of its migrations ever rebuilds a table, date it after `20261229211016_AddCustomFieldTargets`, because its saved model wouldn't have what release 2 added. New dates for the two aren't needed, and would break the test project that has them recorded.

## The joining pieces
`git log --grep '^\[joins'` lists them. Each says which pull requests it joins. Conflicts that are only text are solved in the merges.

**Different from the combined branch on purpose:** without #308 the sync keeps `MergeSync.PlaceSubsensesOfMerged`. It only runs for merges made in FW Lite, and those are switched off in this release, so nobody gets there yet. Random histories (`RandomSubsenseMergeTests`) found that it stopped the sync for good when a merged subsense was moved on to a third word; that is cured. **Turn on merging in Lite projects only together with #308:** with it the tree is never changed by a move, and both sides agree after one sync instead of two. Taking it in now would give it model version 7, which the reviewed mark has on the combined branch, and a new column.

## Checking by content
`python3 lab-notes/release2/compare.py origin/claude/lab-groundwork-together HEAD origin/claude/lab-batch38 lab-notes/release2/pull-requests.tsv`
It follows every line that only the combined branch has to the pull request it is from. `#n` is out. Read `LOST` and `JOIN`: a line that should be here, and one that no pull request has. It found four losses, now cured. Files that only the combined branch has aren't listed, and neither are saved test data, translations and generated types.

## The independent reading (January 1, 12:00 to 13:00 UTC)
The differences in the product code of the backend were gone through (not those in tests): lines that only the combined branch has and that no pull request has, lines that only this branch has, and lines that were lost or doubled. The same lists for the viewer were read by title and for what can lose text.

**Faults of this branch, cured:**
- **Each new word was stored twice**, the second time after its custom texts. A merge had left both versions of the same line.
- The sync stopped for good after a merge in FW Lite whose subsense was moved on (not reachable yet, see above).
- A stored patch of a reversal entry's parent threw instead of being left out.
- Three texts of the guide were mixed up, and the page about merging described an undo that nobody has in this release.
- Tests: CI was red in 27 tests. Apart from the first fault above all were tests or saved data of the combined branch or of an older pull request.

**The names of tests that are missing:** each is missing on the combined branch too, because a later commit renamed or replaced it.

**Old and new apps:** develop and release 1 store all 99 kinds of changes that this release can send them in the same way, and reading them back gives the same (`OldBuildTests`). The saved sena-3 project of release 1's branch upgrades to model version 6 and syncs.

## Taken in afterwards (January 1, 15:10 UTC)
From `claude/lab-batch40`: afb976b5a (pictures in merged meanings; part of version 4, so it can't come later), c1bc9fd04, 60965d047 with aa677c4fe, 23e635175, 9b93c2ace, and of be62991cc the line in `MergeSync`. Not needed: 610207d2c, 40ace1d69, df4684806.

**Taken in on the evening of January 1** (from `claude/lab-batch40` at 9d1439a89 and from #288 and #298):
- dcc07e406: what FieldWorks took out of a word stays when FW Lite deletes that word, also when it had come there with a merge (#385 with #288). `MovedIntoDeleted.cs` is as there, without the part for #143, which is out.
- 255dd1767: the reversal index no longer shows the link of a merged meaning that FieldWorks removed (#233 with #288).
- cc6f1d74c (773ddec50 on #288): what FieldWorks adds to a word that FW Lite merged goes back with it when the merge is undone. It can't be reached yet, because merging in Lite projects is off.
- 4f95df57d and c941bb600 of #298: the history of a meaning has the merge that joined another one to it, and Activity says when a link was not made and where a meaning came from.
- Tests that this release has the code for, but had lost, because they are in files that only the combined branch had: `MergeCustomTextsTests`, `MergeCustomFieldTests`, `RandomCustomTextMergeTests`, `NewFieldsInMergesTests` and the part of `PictureInTwoMeaningsTests` without restoring. They found nothing.

Not needed: c852efc67 (#354 is out), a95d60b89 (#302 is out), 044e73b6d (#308 is out).

**Taken in on the night of January 1:**
- **#369, which was open for a decision.** When a FieldWorks user deletes an example while somebody in FW Lite moves its meaning to another word, Send/Receive can leave an example with a new id and its translation with the old one. Then the sync of that project stopped at every try. It brings no change type and no migration. Release 1 and develop still have the fault: a project that stopped there goes on with release 2.
- **#408**, and what is added late to a word that FieldWorks merged (`NewInMerged.cs`, `FieldWorksMerges.cs`, from `claude/lab-release2-reader41`, part of #391). Here it has one piece that #391 doesn't need: the server merges in a copy of the database, from which only commits come back, so `SyncWorker.CopyMergesOfFieldWorks` also brings back which words FieldWorks merged. They are in the server's database only (`LocalState`, a table that develop has too). Going back to release 1 keeps them.
- Found while it was read once more here: late meanings and examples came in the order of their ids, not in the one that somebody gave them. Cured, in `claude/lab-batch41` too. New tests: what somebody writes after the merge was synced, and everything that can come late through the server's own sync (`MergeInForkTests`).
- 132260f82, 2894e84a9 and d4d7ad12f of `claude/lab-twin-fixes`: the order of complex form types in a merge, and pieces of a text and references that have no text. Without the last two, the next sync wrote the same text again.

Not needed: 3ac4ee884 (#338 is out).

## Still to do
1. A merge in the real app. A custom field, a reversal entry and a variant were tried in Chromium at both sizes: in a FieldWorks project, in a new FW Lite project, and in one made with release 1's app.
2. The rest of the sync simulator. `SyncChecks` isn't on this branch. With small changes, in a worktree that isn't pushed, its 36 tests of merged words, killed merges and late work of two FieldWorks users passed with the real Send/Receive, before the last commits about citation forms were merged.
3. Random merge histories over many seeds (`MERGE_SYNC_HISTORIES`). 120 histories with subsenses, merges on both sides, undo and deletes passed.
4. Done: the app beside older ones over a real sync, see [the rollout page](rollout.md).
5. In the sync results, 20746451 and 1aead441 say which words changed after late edits and with new custom fields. Here it is done as on #407 and #303.
6. When another device merges a word while it is open in the "Edit word" dialog, what was typed stays on the screen but can't be saved or copied with a button (80bc41fb on the combined branch).
