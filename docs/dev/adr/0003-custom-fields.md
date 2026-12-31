# ADR 0003: Stored format of custom fields

Status: Accepted for the first release that syncs custom fields

## Context

FieldWorks lets a project add custom fields to its words, meanings and example sentences (and to classes that FW Lite doesn't show). What FW Lite stores about them can't be taken back: a stored change has to be readable, and mean the same, for as long as projects exist.

There were two unreleased designs. This one was made for text that people see and edit in FW Lite. The other, **the typed-sense trial**, was made to carry everything FieldWorks knows through the CRDT, so that liblcm can later work on the same database. That goal counts here too: it must stay possible without converting stored data a second time.

The trial holds two formats:

- **The FieldWorks copy:** one side record for each FieldWorks object, written only by the sync with FieldWorks, and off by default.
- **The typed layer:** `Details` beside FW Lite's own entities, and typed records for the classes that FW Lite has no entity for. A field that FW Lite has is stored in the layer only when its value differs.

## Decision

**This format holds what FW Lite shows or edits. The trial's typed layer is the way to add the rest later, beside it, with each value stored in one place.** Nothing that is stored now has to change for that.

1. **Values are on the object they belong to,** in `CustomFieldValues.Texts`, by the id of the field. One change sets one text in one writing system (`SetCustomFieldTextChange`).
2. **Definitions are synced records of their own** (`CustomFieldDefinition`), written only by the import and the sync with FieldWorks. Class, type and destination class are stored by FieldWorks' names, not as a closed list. (The .fwdata file has a number for the destination class.)
3. **The id is made from class, type and name** (`MakeId`): the same on every device, and in FieldWorks projects opened directly. The name is normalized to NFC for that. The spelling of the types ("RA", "GenDate") and the normalization are part of every stored id and can never change.
4. **A definition says everything that FieldWorks needs to make the field again,** including the class of its values and their list (table below). Both are in the create **and** the edit change, because a field that is deleted and made again with another list keeps its id, and a second create of a record that exists does nothing. A field remade with another type is another field.
5. **A new kind of value is only ever added beside the texts:** a new nullable member of `CustomFieldValues` + a new change type + a model version that lists it. Nothing is added to the meaning of `Texts` or of the text change. A member that is missing means "not known", never "no values", as `CustomFields` itself already does. A kind may go into the typed layer instead of a new member, but only into one of the two, and under the id of our definition. List items need a change for each item: with one change for the whole list, two people who each add an item keep only one.
6. **A new property of a definition** goes into both changes, and needs a model version that lists both: an older app applied them without it, and has to do that again after its upgrade. In the edit it must be able to be missing, which means unchanged, and is not the same as null (`Optional`): else every edit by an older app would empty it.

### What FieldWorks keeps about a field

Read from liblcm's `FieldDescription`, its metadata cache and the `CustomField` element of the .fwdata file.

| In FieldWorks | Here |
| --- | --- |
| `Class`, `Type`, `Name` | Stored, and part of the id |
| `Userlabel`, `HelpString`, `WsSelector` | Stored: `Label`, `Help`, `WsSelector` |
| `DstCls` (destination class) | Stored as a name: `DestinationClass`, such as `CmPossibility` or `StText`. Null where FieldWorks writes none: values that aren't objects, or objects of any class |
| `ListRootId` | Stored: `ListId`. Null without a list. The list itself isn't stored and may be gone in FieldWorks, so this isn't a Harmony reference |
| `Id` (flid) | Left out: given out again at each load |
| `Custom`, `IsCustomField` | Derivable: always true here |
| `CustomId`, `Min`, `Max`, `Big`, `XmlUI` | Left out: liblcm doesn't write them to the file, so they are gone after each load |
| Signature in the metadata cache | Derivable: the name of the destination class |
| `IsDirty`, `IsInstalled`, `MarkForDeletion`, `DataOccurrenceCount` | Left out: the state of an edit, or a count |

`AllThatFieldWorksKeepsAboutAField_IsStoredOrLeftOutOnPurpose` fails when liblcm gains a property or writes another attribute.

### Every place that a new kind of value must be added to

A kind that is forgotten in one of these is dropped there without an error:

- `CustomFieldValues`: `Copy`, `Diff`, `All`, `GetReferences`, `RemoveReference`. For list items the last two have to name the items as well as the fields.
- `MiniLcmApiWriteNormalizationWrapper.NormalizeCustomFields`, which builds a new object from `Texts` alone.
- `MiniLcmApiValidationWrapper.CustomFields` and `MultiStringValidator.ValidTexts`, for each kind's own rules.
- What brings values back when a deleted object is created again: `CustomFieldsBeforeDelete`, `KnownCustomFields`, `CrdtCustomFieldApi.NewObjectChanges`.
- The sync: `CustomFieldValuesSync`, `CustomFieldsSync` (the snapshot, and values that the CRDT didn't take), `UnresolvedMedia`.
- FieldWorks: `ReadCustomFields`, `WriteCustomFieldTexts` and `ValuesAreSynced` in `FwDataMiniLcmApi.CustomFields`.
- On branches with merging of words: `CustomTextMerge`, `EntryMergeUndo`, `MergedTexts`, and `merge-plan.ts` and `merge-edit.ts` in the viewer.
- The change type itself: `LcmCrdtKernel` (a **new** model version once the current one is released), `UseChangesTests`, the pinned JSON in `CustomFieldChangeTests`, the generated TypeScript, and `change-summary.ts`.

## Evidence

The code of both designs was read, and both ran through the same cases: two devices that sync, both orders of the edits, and a full replay. The part of the trial that connects liblcm (`LcmStore`) needs a liblcm that isn't released, so it was read but not run.

**Both designs side by side** (`RealCustomFieldTests` for the trial, on the lab branch `claude/lab-stored-formats-real`; `ForkCustomFieldCasesTests` for this design, on `claude/lab-stored-formats-real-fork`):

| Case | FieldWorks copy | Typed layer | Here |
| --- | --- | --- | --- |
| Two people edit two fields of one object | The earlier edit is lost | Both stay | Both stay |
| Two people edit two languages of one field | The earlier edit is lost | Both stay | Both stay |
| Two people each add an item to a list field | The earlier one is lost | The earlier one is lost | Can't be stored yet |
| A field is deleted while somebody edits a value | Depends on the order | Depends on the order | Gone, in both orders |
| A kind of field that the app doesn't know | Stored, but reading that meaning through the trial's reader fails | The whole change is skipped until the upgrade, or refused if it comes from the same model version | The definition is shown, a text for it does nothing |

**It can be added later** (`DoorOpenTests` on the lab branch `claude/lab-formats-door-open`: a small version of the typed layer, beside a real build from before it). Numbers, list items, a number on a class without an entity here, and `Details` on a word were added as a new model version.

- A project of the older build opens with the same contents and the same stored changes: `AProjectOfTheOldApp_OpensWithNothingConverted`.
- The older build passes the new changes on as they were, keeps working, and has all of it after its upgrade: `TheOldApp_PassesTheLayerOnUnchanged_AndHasItAfterItsUpgrade`, `OldAndNew_EditOneWordAtOnce_AndNothingIsLost`, `RandomEditsOfOldAndNewApps_EndTheSame`.
- Both designs make the id of a field from data that a definition here has: `TheTrialsFieldId_CanBeWorkedOutFromOurDefinition`.

On this branch:

- Edits at the same time, in one language and in two: `EditsOfOneFieldOnTwoDevices`, `ASingleText_NeverHasTwoLanguages`. Delete against edit: `ADeletedField_IgnoresEditsAndStartsEmptyWhenRemade`. Random histories in any order: `RandomEditsInAnyOrderOfArrival_EndLikeAFullReplay`.
- An older app keeps changes that it doesn't know, and the upgrade applies them: `CustomFieldChangesStoredByAnOlderApp_AreAppliedAfterTheUpgrade`.
- Another list on the same field: `AFieldRemadeWithAnotherList_HasThatList`, `AListFieldRemadeWithAnotherList_HasTheSameIdAndTheNewList`, `AListFieldRemadeInFieldWorks_GetsItsNewList`.
- What a server that doesn't know a property cleared comes back with the next sync, once: `WhatAnOlderServerCleared_ComesBackOnce`.
- Pinned ids and JSON: `IdsNeverChange`, `IdsOfEveryTypeOfFieldWorksDialogNeverChange`, `ATypeIsSpelledAsInTheFile_AndItsIdNeverChanges`, `ANameHasOneId_HoweverItsAccentsAreStored`, `SerializedChangesNeverChange`, `DefinitionChangesWithoutTheClassAndListOfTheValues_AreRead`. The library that makes the ids normalizes names too, so taking out our own normalization changes nothing today. The pinned ids notice when that stops being true.
- A whole public sample project: `Sena3SyncTests.FirstSyncOfCustomFields_BringsAllTextsAndLeavesFieldWorksAlone`.

Only on the lab branches `claude/lab-stored-formats` and `claude/lab-stored-formats-attack`, which are never merged:

- There is room for every FieldWorks type: `TextsStoredToday_AreReadUnchangedByAContainerWithEveryFieldWorksType`, `ValuesOfEveryFieldWorksType_HaveAPlaceBesideTheTexts_AndTodaysAppStillReadsItsTexts`, `ADefinitionOfAnyClassAndType_IsStoredAndSynced_AndTakesNoText`. That is about JSON, not about rules for applying changes.
- Rule 5 holds through an upgrade, a downgrade and another upgrade: `AnOlderAppThatEditsAFilledLink_IsUpgraded_Downgraded_AndUpgradedAgain_AndEndsLikeTheOtherDevice` (tried on a link, which works the same way).
- A second create is ignored: `ARecordWithAComputedId_MadeOnTwoDevicesAtOnce_IsOne_AndKeepsAnEditMadeBetween`.

## The trial's arguments that hold

- Every type and class of FieldWorks needs a home, not only the text that FW Lite shows. The typed layer holds numbers, dates and list items today; here there is only a rule for them. **Taken:** definitions of any class and type can be stored, decision 4 completes them, and the layer is how values follow.
- One general change can merge texts by writing system. The typed layer does. An earlier version of this record held the opposite against it; that is true only of the FieldWorks copy.
- With name, id and type in the key of each value, stored JSON can be read without looking anything up. True, but the definitions are in the same database.

## Considered and rejected

- **The FieldWorks copy, for values.** All custom fields of an object are one value there, so the later of two edits replaces the earlier, also when they are of different fields.
- **The typed layer's key for each value** (name, id and type). The types are a closed list inside every stored key, so a later type can't be read by an older app. Its id leaves out the type, so a field that is remade with another type shares the key of the old one.
- **Definitions as part of one project record,** as in the typed layer. It holds the same facts. But values can't refer to a field in it, so deleting a field doesn't take its values along.
- **A catch-all member for kinds that an app doesn't know.** It would work, but snapshots never travel, and one must equal what a replay gives. An older app skips the unknown change, so it would keep data that its own replay can't produce.
- **The list as part of the id.** Another list would then be another field, as another type is. That is also safe, but it makes a list part of an id that is stored for good, and ids of list fields are already made without it. The edit change does the same with less.
- **The list only in the create change.** FW Lite would keep the first list for ever.

## Known weaknesses

- Definitions are read for words, meanings and example sentences only. The format has room for the others.
- When values of list fields are synced later, values from the old list may still be there after the list changed. The change that sets them has to say what happens then.
- An edit of a definition carries all its properties, so the later of two edits wins as a whole. Only the sync with FieldWorks writes them. If a server that doesn't know a property edits a definition, that property is gone until a server that knows it syncs. The two can't take turns for ever, because the older one doesn't see the difference (argued, no older server was run).
- Two fields in one class and type whose names differ only in how accents are stored have one id. liblcm allows that. The import and the sync then fail before they change any word, with an unclear message (`TwoFieldsWithOneId_StopTheSyncBeforeItChangesAnything`).
- Paragraphs, numbers, dates and list items have no rules for applying changes yet. Paragraphs have no value in the trial either.
- **A definition for a class that an older server doesn't read looks deleted to it.** It knows the change, so it doesn't wait for its update, and its sync takes a field that FieldWorks seems to lack as deleted there (`ADefinitionForAClassThatTheOldAppDoesNotRead_LooksDeletedToItsSync`; what the sync then does was read, not run). So a definition for a new class has to come with a type of change that is new too. The older server then refuses to sync until it is updated.
- **All records share one space of ids.** The app that has both refuses a record with the id of another kind of record. When two devices each make one of them offline, the later one is left out on every device, without an error (`ARecordWithTheIdOfAnotherKind_IsRefused`). Whoever adds a kind of record gives it an id of its own where FW Lite may have the same FieldWorks object, as the typed layer does.
- What an older app doesn't show, it doesn't merge either: when it merges two words, the `Details` of the one that goes stay with that one. The merge has to learn them before they are used.
- In the tests on this branch older apps are imitated by rewriting a database. The lab tests ran a real build of the combined branch from before the new model version. No released build was run. An app from before model versions gets no protection from decision 5, and whether every released build rebuilds its snapshots after a downgrade wasn't checked.

## What would make us think again

- FW Lite is to edit numbers, dates or list items before the typed layer exists. Then those kinds get members here.
- A FieldWorks type turns up whose values can't be stored by field id. None is known.
- Something has to read values without access to the definitions. Then the readable key is worth its size.
