# ADR 0003: Stored format of custom fields

Status: Accepted for the first release that syncs custom fields. What rests on the other design is provisional, see [Evidence](#evidence)

## Context

FieldWorks lets a project add custom fields to its words, meanings and example sentences (and to classes that FW Lite doesn't show). What FW Lite stores about them can't be taken back: a stored change has to be readable, and mean the same, for as long as projects exist.

There were two unreleased designs. This one was made for text that people see and edit in FW Lite. The other, **the typed-sense trial**, was made to carry everything FieldWorks knows through the CRDT, so that liblcm can later work on the same database. That goal counts here too: it must stay possible without converting stored data a second time.

## Decision

1. **Values are on the object they belong to,** in `CustomFieldValues.Texts`, by the id of the field. One change sets one text in one writing system (`SetCustomFieldTextChange`).
2. **Definitions are synced records of their own** (`CustomFieldDefinition`), written only by the import and the sync with FieldWorks. Class, type and destination class are stored by FieldWorks' names, not as a closed list. (The .fwdata file has a number for the destination class.)
3. **The id is made from class, type and name** (`MakeId`): the same on every device, and in FieldWorks projects opened directly. The name is normalized to NFC for that. The spelling of the types ("RA", "GenDate") and the normalization are part of every stored id and can never change.
4. **A definition says everything that FieldWorks needs to make the field again,** including the class of its values and their list (table below). Both are in the create **and** the edit change, because a field that is deleted and made again with another list keeps its id, and a second create of a record that exists does nothing. A field remade with another type is another field.
5. **A new kind of value is only ever added beside the texts:** a new nullable member of `CustomFieldValues` + a new change type + a model version that lists it. Nothing is added to the meaning of `Texts` or of the text change. A member that is missing means "not known", never "no values", as `CustomFields` itself already does.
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

**The trial's code was not read.** A reconstruction from two summaries of it stood in for it, so nothing here is evidence about the real code. Marked *provisional* below: what would have to be looked at again once that code is read. Everything else was measured on this design and is true of it alone; it doesn't say that the trial does worse.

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

## The other design's arguments

- Every type and class of FieldWorks needs a home, not only the text that FW Lite shows. **Taken:** definitions of any class and type can be stored, decision 4 completes them, and decision 5 says how values follow.
- With name, id and type in the key of each value, stored JSON can be read without looking anything up. True, but the definitions are in the same database.
- Its own notes lean to a dedicated change for each type, as here.

## Considered and rejected

- **One general change that carries whatever differs, by property name** (*provisional*). If it carries a field's value whole, two people who add different languages keep only one (`Reconstruction_A1_AChangeByPropertyName_KeepsOnlyTheLaterOfTwoLanguagesOfOneField`, lab branch, about the reconstruction only).
- **A readable key for each value** (*provisional*). No use was found that needs it. It costs under half a percent in size, so this isn't a strong rejection.
- **Definitions as part of project information instead of synced records** (*provisional*). A deleted field takes its values along on every device because the values refer to a record.
- **A catch-all member for kinds that an app doesn't know.** It would work, but snapshots never travel, and one must equal what a replay gives. An older app skips the unknown change, so it would keep data that its own replay can't produce.
- **The list as part of the id.** Another list would then be another field, as another type is. That is also safe, but it makes a list part of an id that is stored for good, and ids of list fields are already made without it. The edit change does the same with less.
- **The list only in the create change.** FW Lite would keep the first list for ever.

## Known weaknesses

- Definitions are read for words, meanings and example sentences only. The format has room for the others.
- When values of list fields are synced later, values from the old list may still be there after the list changed. The change that sets them has to say what happens then.
- An edit of a definition carries all its properties, so the later of two edits wins as a whole. Only the sync with FieldWorks writes them. If a server that doesn't know a property edits a definition, that property is gone until a server that knows it syncs. The two can't take turns for ever, because the older one doesn't see the difference (argued, no older server was run).
- Two fields in one class and type whose names differ only in how accents are stored have one id. liblcm allows that. The import and the sync then fail before they change any word, with an unclear message (`TwoFieldsWithOneId_StopTheSyncBeforeItChangesAnything`).
- Paragraphs, numbers, dates and list items have no rules for applying changes yet.
- Older apps were imitated by rewriting a database. No released build was run. An app from before model versions gets no protection from decision 5, and whether every released build rebuilds its snapshots after a downgrade wasn't checked.

## What would make us think again

- The trial's code shows changes per writing system, and carries whole projects with types that have no place here.
- A FieldWorks type turns up whose values can't be stored by field id. None is known.
- Something has to read values without access to the definitions. Then the readable key is worth its size.
