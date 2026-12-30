**Added in the twenty-fourth batch** (allomorphs, the device's language, what's new, grammatical info in merges, search in custom fields, a dictionary without FieldWorks, sharing links that are switched off, button labels, approving a plugin's request, unreadable FieldWorks records, restoring custom fields, the tester's data fixes). **Model versions:** none is new, 7 stays the reviewed mark and 8 subsenses. 9 is kept for the default view and 10 for fields that are read-only. **Migrations:** `AddCustomFieldsToEntrySearchTable` (#321, made again as 20261230022843) is the last one of FW Lite, and `AddProjectLinks` (#315, made again after the index for the sync of commits) the last one of the server:

| Pair | Change |
| --- | --- |
| #321 and #310, #308, #314 | The migration of #321 is made again behind theirs. It empties the search table, which is filled again when the project opens |
| #321 and #192 | The index is only refreshed when searched text changed. Custom texts count as searched text, because the comparison uses the whole search record |
| #321 and #273 | The list by gloss searches and filters custom texts too, in both kinds of project |
| #321 and #296 | The test of the index restores through the calls that allow used ids |
| #319 and #243 | A meaning that first moves to another word and is then combined. The newest #243 keeps the info of all other words during the move, so `LexEntryMerge` is as in #319 and the words also get a form of the new word. An earlier try (`HoldInfoOfWords`) left words with info of the old word: don't take it again. **No conflict shown** |
| #344 and the batch's own lock for the server's migrations | Both did the same. #344's `OneAtATime` stays, for the migrations and what is added after them. Added here: it goes on when another server has just created the database. #344 has the same fix since ac38a09de, not merged here |
| #342 and #319 | Different steps of `LexEntryMerge`, both stay |
| #233 and #302, #143 | A restored word or meaning gets its reversal entries back, solved in `claude/lab-restore-reversal-on-everything` |
| #298 and #328 | The page for merging in a FieldWorks project no longer says that the other lexeme form will be lost. It says **Kept as an allomorph**. A text that is replaced in the form that stays is still listed as lost |
| #319 and #292 | The same when a meaning has the empty info that new ones get |
| #288 and #308 | A meaning that has only texts can be merged within its tree in FieldWorks: into a sibling, its parent or a subsense. The newest rule of #288 recognises that too. Nothing to change, new test |
| #288 and 704b23033 | Both fix texts that FieldWorks has when words are merged, at different places. Both stay |
| #324 and #164 | Loading a project reports a store of writing systems that can't be saved, and a record that can't be read, in one class (`LfLcmUi`). Both stay |
| #328 and #193 | The reason why a morph type can't be chosen: the text of #193, and the extra reason of #328 says "in FieldWorks" as well, because "FieldWorks Classic" is also a view here |
| #329 and #202 | What is typed in the dialog for an allomorph is kept like in the other dialogs, also when the connection is lost |
| #329 and the morph types | `MorphTypeKindExtensions.IsAffix` replaces `LcmHelpers.IsAffixMorphType`. A stem with allomorphs can't be made bound, or the other way round |
| #323 and #184 | The page's `lang` attribute follows the language that the app starts in |
| #327 and #309, #310 | What's new also announces the reviewed mark and the meaning index |
| #331 and #218 | The row for a new dictionary is a `HomeRow` |
| #331 and #299 | The grey dot for a project without a server stays |
| #331 and the list that says what is hidden | An empty dictionary has its own text there |
| #315 and the index of the commits | Its migration comes after that index, so its model has the index too |
| #315 and the index of the commits | **No conflict shown;** `SeveralPodsCanMigrateTogether` failed. With two pending migrations, servers that start together applied `AddProjectLinks` twice. #344 holds one lock for all of them, so whichever of the two is merged second needs #344 |
| #331 and the test of the sync dot | **No conflict shown.** A project without a server says "Only on this device", so the demo's simulated sync names its server now, and both texts are tested |
| #336 and the closing of dialogs with Back | A plugin keeps its waiting requests when an entry that it opened is closed. **No conflict shown,** a Playwright test of #336 failed. Back closes that entry here, so the newer test of #336 for a step back expects that, too |
| #329 and #327 | Notifications stay off the buttons of an open dialog |
| #332 and #327, #329, #331 | Their new labels follow the standard. `eslint` checks labels, so any branch merged later has to follow it as well |
| #332 and #308 | The number of a meaning in a label is a text (1.1) |
| #332 and #298, #316 | The help page about merging has the new labels and the new limits |

**Also met here for the first time, tested, nothing to change:** search in custom fields after merging words, undoing that and going back to an older version (random edits on two devices; after every step the index has exactly the texts of the words); custom texts that come back with an older version, with subsenses, marks and merges in the project; the reviewed mark with random merges and trees; an allomorph list beside merged words; the button for a new comment in a narrow panel; the longer preview of a word. **By reading only:** an unreadable record in a project with subsenses, reversal entries or allomorphs (all of them are read before a sync changes anything, and every later access stops), restored custom text and the reviewed mark (`SetCustomFieldText` counts as a change of the word), the note beside **Undo merge** in a dictionary without FieldWorks (it is only shown for projects that FieldWorks has).

**Known limits:** in a FieldWorks project that is opened directly, a recording chosen in a custom field still loses to the one of the word that stays if its file isn't on this computer. One random history (seed 5 with 8 histories: a sync that is killed before its snapshot, then an undo) loses 3 meanings, as before this batch.
