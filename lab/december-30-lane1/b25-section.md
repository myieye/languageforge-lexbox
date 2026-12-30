**Added in the twenty-fifth batch** (a default view for the team, fields that are read-only, the question for a view at the first start, comments on a meaning, buttons for special letters, working with the keyboard only, a tree that moves don't change, restoring in the order of FieldWorks, a notice for lost access, final formats of three changes, the tester's data fixes). **Read this first:** This build and the one of batch twenty-four don't understand each other's subsenses: they show as ordinary meanings, with "Unknown" in History. A reviewed mark that the older build took away counts as reviewed again here. A project opened with the older build opens, but its upgrade is skipped with an error in the log, and the next replay loses its subsenses. Start with a new data folder, new test projects and an empty test server. **Model versions:** 9 is the default view, 10 the read-only fields. **Migrations:** `AddViewAssignment` (#333, made again as 20261230074358 behind the search table of #321) is the last one of FW Lite. The server has no new one. The next batch takes model version 11:

| Pair | Change |
| --- | --- |
| #288 and #308 | #288 has `claude/fix-merged-subsense-place` now, because without #308 subsenses lose their parent after a merge. Here #308's sense tree does that, so `MergeSync.PlaceSubsensesOfMerged` and its helpers are left out. All 56 tests stay (37 when it was first compared, the branch got more). Twelve expectations follow #308, with the reason in the test: a moved meaning stays below its parent and only gets another place there (10), a new meaning only becomes a subsense if it says so (1), siblings keep the order of FW Lite's list (1). Whichever is merged second has to do the same |
| #288 and #308, the order | **A fault found by those tests, no conflict shown.** The sync could move a meaning that stood between subsenses, instead of the subsenses. An older move from an offline device then changed the order of meanings that nobody had moved. `EntrySync.ReorderSenses` moves the subsenses now |
| #288 and #111 | #288 had an older copy of #111's code, in which a new part of speech gave a word in a text the wrong info. It has #111 itself now. Same code as here already |
| #143 and #308, #325 | What FieldWorks reorders while a word is deleted comes back in that order. The place for a moved meaning also leaves out the meaning itself (`movedId`), as #308 needs |
| #243 and #308 | A meaning that moves to another word: the words keep their form as in the newest #243, the parent as in #308 |
| #333 and #321 | The migration is made again behind the search table |
| #333, #334 and #321 | Both added a sign that custom fields are known. There is one now, `settled` |
| #347 and #351 | Both put the focus somewhere after a deletion. #347 stays: the next meaning or example, then the button to add one. The tests of both stay |
| #351 and #354 | Closing the comments gives the focus back. When a meaning's own button opened them, it is that button, new test |
| #346 and #333, #334 | A manager's default comes before the answer for the device, and where there is one nobody is asked. A default that was deleted doesn't count. Taken from the trial `claude/lab-first-start-default-view`, with its tests |
| #346 and #331, #327 | The hint for people without a dictionary stands in the new home page. "What's new" doesn't announce the question: only people who are new get it, and for them "What's new" is quiet |
| #327 and #354 | Starting a comment on a meaning is behind a flag, so "What's new" doesn't have it yet |
| #341 and #329 | Allomorphs aren't a field of the view. They are read-only when the view makes all fields of the word read-only, new test |
| #333 and the reviewed mark | **No conflict shown,** a test failed: every type of change has to say whether it can make a reviewed word old. A default view can't |
| #308 and the sena-3 test project | The change for a parent has its final name, also in the saved project (eight changes and the list of model version 8) |
| #308 and #243, #171 | Two tests of moving a meaning to another word expected a place in the list to make it a subsense. Only the sync says that now |
| #329 and #308's small faults | A word with allomorphs can't change between bound and unbound in the Classic view (final `claude/lab-small-faults`) |
| Lane 3's part and #308 | **No conflict shown.** The merge lost the line that counts the merges repeated in FieldWorks; three tests found it |
| #332 and #333, #334, #350, #351, #353, #354 | **No conflict shown** in the tests: new labels and dots follow the standard ("Manage views", "Start a conversation..."). The E2E helper for pictures looked for the old "Submit", which stopped three E2E tests of batch 24 |

**From lane 3's part, where these meet for the first time:**

| Pair | Change |
| --- | --- |
| #334 and #310 | The meaning index waits for the team's view, too, or it would show other names for a moment |
| #334 and #321 | A project shows its words when the custom fields are known as well. They came a moment later and pushed the meanings down |
| #340, #341 and #174, #203, #308, #133 | Variants, custom fields, subsenses and the morph type follow a read-only mark. What is being typed is saved when another view closes its field |
| #343 and #316, #298 | The buttons for special letters are also on the page for adding words and where a word to merge with is picked |
| #337 and #328 | A circumfix that FW Lite makes has its two parts, which are listed as its allomorphs. The sync checks don't expect circumfixes without parts any more |
| #338 and #168 | The links of variants are named like those of components |
| #351 and #133, #316 | A word that couldn't be saved stays a draft and is offered again |
| #352 and #192 | Results that are found in a definition are within reach of Tab |

**Also met here for the first time, tested, nothing to change:** restoring a deleted word with subsenses, custom fields and reversal links after FieldWorks changed it; the notice for lost access beside the text "Only on this device"; the trees of random merges with the order of #308; the default view with the reviewed mark, subsenses and the device's language; comments on a meaning that is deleted. **By reading only:** merging two circumfixes (FieldWorks' own merge moves the parts like other allomorphs, so there can be two equal ones); a view that makes one field read-only and restoring an older version of the word (a view only guards typing, not a restore); #344 and #348 (the newer commits only bring tests).

**Known limits:** merging two words whose single custom text is empty writes an empty element for it into the FieldWorks file ("Singular" in sena-3). That is FieldWorks' own merge, no text is lost, and the sync checks list it as a known failure. See also the first lines about older test projects. The newest #351 (dfe631baa, words that are saved one after another when saving is slow or fails) isn't in: it changes the same place as #133's drafts here, and needs its author.
