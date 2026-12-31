**This branch (`claude/lab-stored-formats-real`) is a throwaway lab branch, cut from `lcm-typed-sense-trial` at 2fb43b2. It must never be merged anywhere.**

# Facts about the real code of both sides

Lab note: measurements, no recommendation. The sides:

- **A**: "MiniLcm extended" on the trial: `FieldWorksData` records and the `Fw*` types.
- **B**: "liblcm on Harmony" on the trial: `Details`, `ILcmEntity`, `EntryReference`, `ReversalEntry`.
- **Fork**: `claude/everything` at 61408af01. Its tests are on `claude/lab-stored-formats-real-fork`.

How sure each fact is: **run** = a test here asserts it on two devices that sync, in both orders of the edits, and again after a full replay.
**read** = read in the code only. That is all of `LcmStore`, which needs an unreleased liblcm and wasn't built. File and line are at 2fb43b2, below `backend/FwLite/`.
In B, an "edit" in a test is the change that `LcmStore`'s save makes (`FieldEdits.DiffEntity` into `EditFieldsChange`), written without liblcm.

## The seven assumptions of 02-reconstruction-assumptions.md

| # | Assumption, short | A | B |
|---|---|---|---|
| A1 | A custom field edit is one general change that carries each differing property whole; the later wins | **Right, and coarser than assumed.** All custom fields of an object are one property, so two people who edit two different fields also lose the earlier edit (`Changes/EditFieldWorksDataChange.cs:20-23,47`, `FwSense.cs:9`; run) | **Partly.** One general change by property name: right (`Changes/EditFieldsChange.cs:12,23`). Whole values: **wrong for texts in several languages**, which go per writing system, and wrong between fields (`Changes/FieldEdits.cs:69,135-158,179-197`; run). Right for a single text, number, date and list items: the value is replaced whole, a list field with several items too (`FieldEdits.cs:82-83,110`; run) |
| A2 | Values are a closed list told apart by a type name, no fallback | **Right for reading, wrong for storing.** The type is in the key, not in the value (`MiniLcm/Models/CustomFields.cs:74`); a type it doesn't know makes the reader throw (`:169,180`). Storing and syncing never look into it (`FieldWorksData.cs:53`), so no commit fails (run) | **Right.** The same closed list. An unknown type throws when the change is applied (`FieldEdits.cs:190`, `CustomFields.cs:77-78`). If the change comes from a newer model version, Harmony skips the whole change and replays it after the upgrade; if not, the commit is refused and sync stops (both run) |
| A3 | A reference is one object with a list; adding a component is a change of one item; circles are looked for only on open; the repair is the same everywhere | **Mostly wrong.** All references of an entry are one property of the entry's record (`FwEntry.cs:13`), so any edit replaces them all. No circle check and no repair anywhere (run / read) | **First half right, second half wrong.** One entity, items edited one by one (`LcmEntity.cs:106`, `LcmDetails.cs:341-364`, `FieldEdits.cs:160-177`; run). Circles of references are **not** looked for, on applying (run) or on opening (read: the repairs on open are for subsenses and grammatical info, `LcmStore/EntityStore.cs:79-131`). For complex forms, not variants, opening also applies FW Lite's copy, where the later link of a circle was refused (`LcmStore/MiniLcmBridge.cs:43-63`; read) |
| A4 | The key is name, id and type | **Right** (`CustomFields.cs:61,74`). Only the id counts for equality (`:72`), and the id is made of the kind of object and the name, **not the type** (`:69-70`) | The same class |
| A5 | The reference is kept whole: grouping, order, "show under", "listed in" | **Right** (`FwEntryRef.cs:12-23`; run) | **Right**, and one component twice is kept as two (`LcmObject.cs:19-23`; run) |
| A6 | The index is an entity with name, description and dates; entries are placed by owner, field and place | **Partly.** A record with name, description, writing system and the id of its part-of-speech list; **no dates** (`FwReversalIndex.cs:4-12`). Entries name their index and parent (`:17-21`) | **Right** (`LcmDetails.cs:610-624`, `LcmEntity.cs:9-38`). The index's own list is an `ItemList` |
| A7 | Nobody edits these in FW Lite | **Right.** Only the import and the sync write them, one way, and only when `StoreFieldWorksData` is on; it is off (`LcmCrdt/LcmCrdtConfig.cs:69`) | **Right for FW Lite.** But people edit them through liblcm on several devices, so there are rules for concurrent edits: `FieldEdits` when applying, and the repairs on open |

## Topic 1: custom fields

Tests: `RealCustomFieldTests` (A, B) and `ForkCustomFieldCasesTests` (fork). All **run** unless marked.
"Texts" are the three single-line text types.

| Case | A | B | Fork |
|---|---|---|---|
| Kinds of value it can hold | Texts, number, date, one item, several items. Paragraphs: definition only (`CustomFieldReader.cs:56,103`, read) | The same as typed values. Paragraphs are left as untyped `LcmObject`s (`LcmFieldMapper.cs:249`, read) | Texts only. Every other type has a definition and no value |
| On which classes | Word, meaning, example, allomorph | Those and notebook records (`CustomFields.cs:34-41`) | Values: word, meaning, example. Definitions: any class name can be stored |
| Round trip of what it can hold | Same values on both devices and after a replay. A whole project: see "Whole project" below | Same values on both devices and after a replay. Whole project not run | Texts the same; definitions of 5 other types the same |
| Definition | A record in `FieldWorksData`: name, kind, label, description, writing system choice, list. No destination class; types it doesn't know become `Unknown` | One project record with a map by class and name: class, name, label, type, destination class (number), writing system, help, list (`LcmProjectInfo.cs:4-12`) | A synced record: class, type, name, label, help, writing system, destination class (name), list, "values are synced" |
| Id of a field | Computed from kind of object and name | Values: as A. Definitions: `class/name` | Computed from class, **type** and name (NFC) |
| Two people, same language | Later wins | Later wins | Later wins |
| Two people, two languages of one field | **Earlier is lost** | Both stay | Both stay |
| Two people, two fields of one object | **Earlier is lost** | Both stay | Both stay |
| Two people add an item each to one list field | Earlier is lost | **Earlier is lost** (the list is replaced whole) | Can't be stored |
| Object deleted by one, value edited by the other | Deleted | Deleted | Deleted |
| The same, object restored afterwards | **Custom fields are empty**: their record was deleted with the object. The next sync with FieldWorks writes them again (read) | Has the edit | Has the edit |
| Field deleted by one, value edited by the other | Delete earlier: the value is back, with all its languages. Edit earlier: gone | Delete earlier: the edited language is back, the others aren't. Edit earlier: gone. liblcm's reader ignores a value without a definition (`LcmFieldMapper.cs:299`, `LcmObjectReader.cs:65`, read) | Gone in both orders |
| Field remade as another type while the old one is edited | One key for both: the later is the only value, of whichever type. The new type's value is lost if the old edit is later | The same. liblcm's reader ignores the value of the wrong type (`LcmFieldMapper.cs:299`, read) | Two fields: the new value stays, the old edit does nothing |
| Definition deleted by one, changed by the other | Not run. It is a deleted record: an edit doesn't bring one back | Later wins: a later change brings the field back | Deleted in both orders |
| Definition deleted, values not touched | Values stay until the sync takes them out | Values stay, the reader ignores them (read) | Values go with it |
| **Unknown type of field** from a newer app | Stored and synced, whatever the model version. **Reading that meaning (so its word) through the reader throws**; FW Lite's own API still reads it | From a newer model version: the whole change is skipped, other properties in it too, until the upgrade. From the same model version: **the commit is refused** | The definition is stored and shown with its type name. A text for it does nothing |
| Snapshot holding an unknown type | As above | Reading throws | The unknown member is skipped |
| **Unknown value** for a known type | Not run; the same converter as above | From a newer model version: skipped until the upgrade | Not applicable: a new kind is a new change type |
| **Unknown property** in a known change | Kept in the change | Skipped when applied, kept in the change and passed on | Skipped when applied, kept in the change and passed on |
| **Unknown type of change** | Kept, passed on, does nothing: Harmony's, the same for all three | The same | The same |
| An app with model version 2 stores the changes, then is upgraded | **On this branch as it is: empty records.** With Harmony reading names in any case: ends the same. See "Older apps" below | **On this branch as it is: the upgrade throws.** With Harmony reading names in any case: ends the same | Ends the same (`CustomFieldUpgradeTests`) |

## Topic 2: reversal entries

Tests: `RealReversalTests` (A, B) and `ForkReversalCasesTests` (fork). All **run** unless marked.

| Case | A | B | Fork |
|---|---|---|---|
| Round trip of an entry | Text in several languages, part of speech, meanings in order, parent | The same | The same |
| The index | A record: name, description, writing system, list of parts of speech | An entity: the same without the list's id, plus dates. The list is an entity owned by it (read) | Not stored. It is the writing system of its entries; no name, description or list, and none if it has no entries |
| Place of an entry | Index id, parent id, number among siblings (only subentries have one) | Owner id, field, kind, order | Writing system, parent id, order |
| Two people, same language | Later wins | Later wins | Later wins |
| Two people, two languages | **Earlier is lost** | Both stay | Both stay |
| Two people link a meaning each | **Earlier is lost** | Both stay. Both have the same place, so the id decides the order, the same everywhere | Both stay. The later one is right after the meaning it was put after |
| Entry deleted by one, edited by the other | Deleted | Deleted | Deleted |
| Linked meaning deleted | The link is taken out of the record | The link stays stored; liblcm's reader leaves it out (`LcmObjectReader.cs:55`, read) | The link stays stored; the API leaves it out |
| ... then restored | **The link doesn't come back** until the next sync with FieldWorks (read) | The link is there | The link is there |
| Meaning deleted by one, linked by the other | Delete earlier: the id of the deleted meaning stays in the record. Link earlier: taken out | Stays stored | Stays stored, the API leaves it out |
| Word with the meanings deleted | Links taken out | Links stay stored | Links stay stored, the API leaves them out |
| Parent entry deleted | **Subentries are deleted too** | The subentry stays stored with an owner that is gone. liblcm's reader takes only what it can reach from the top, so it isn't loaded (`LcmObjectReader.cs:17-22`, read) | The subentry stays; the API shows it at the top |
| Two people move two entries into each other | **Stored as a circle** | **Stored as a circle.** Nothing repairs it: neither is reachable from the top, so liblcm loads neither (`LcmObjectReader.cs:17-22`; `EntityStore.cs:79-110` repairs only meanings; read) | The later move does nothing |
| Two meanings merged by one, the merged one linked by the other | No change for merging. With what a merge in FieldWorks writes: known links go to the remaining meaning; the other person's link stays with the merged one or is taken out, depending on the order | No change for merging. With the same writes: known links go to the remaining meaning, the other person's link stays with the merged one in both orders. liblcm's own merge, read only | The merge changes no reversal entry. The entries keep the merged meaning's id: `GetReversalEntry` leaves the meaning out, `GetReversalIndexRows` follows the merge. The sync takes over what FieldWorks repoints (`MergeCustomFieldTests.ReversalEntries_LeadToTheRemainingMeaning`) |
| Who can edit it | Nobody in FW Lite; one way from FieldWorks | Nobody in FW Lite; liblcm users | Nobody in FW Lite; one way from FieldWorks, whose side is read-only (`MiniLcm/IMiniLcmWriteApi.cs:236-250` at 61408af01, read). The change types and their rules for concurrent edits exist |

## Topic 3: variants and complex forms

Tests: `RealEntryReferenceTests` (A, B) and `ForkLinkCasesTests` (fork). All **run** unless marked. In the fork each component is a link of its own:
the released `ComplexFormComponent`, and `Variant`, which isn't released.

| Case | A | B | Fork |
|---|---|---|---|
| Stored unit | All references of a word in one property of its record | One entity for each reference | One entity for each pair of words (or word and meaning) |
| Several components in one reference, in order | Kept | Kept | Complex form: kept, but not which reference they are in. Variant: one link each, no order |
| One component twice | Kept twice | Kept twice | One link |
| "Show under" with an order of its own | Kept | Kept | No place for it. FieldWorks keeps its own while there is a FieldWorks file (`FwDataMiniLcmApi.cs:2028,2068-2094` at 61408af01, read) |
| "Listed in", also a word that isn't a component | Kept | Kept | No place for it, the same |
| Types | Kept, in order | Kept, in order | Variant: on the link, without order. Complex form: on the word (released) |
| Comment and "hide" | Kept, on the reference | Kept, on the reference | Variant: on each link. Complex form: no place for it |
| Two people, comment in the same language | Later wins | Later wins | Later wins |
| Two people, comment in two languages | **Earlier is lost** | Both stay | Both stay |
| Two people add a component each to one word | **Earlier is lost** | Both stay; the same place, so the id decides the order | Both stay; the same place, so the id decides the order |
| Two people add a type each | **Earlier is lost** | Both stay | Both stay (variant) |
| Two people make the first reference of a word | **Later is lost**: both make the same record, the second create does nothing | Both stay, two references | Both stay |
| Reference deleted by one, comment edited by the other | Delete earlier: **the reference is back**. Edit earlier: deleted | Deleted | Deleted |
| **Two devices make a circle** (x of y, y of x) | **Both stored** | **Both stored** | The later link is refused, the same on both devices |
| Component's word deleted | Taken out of the reference, "show under" too | The id stays in the reference; liblcm's reader leaves it out (`LcmObjectReader.cs:55`, read) | The link is deleted |
| ... then restored by undoing the deletion | **Not back** until the next sync with FieldWorks (read) | There, in its place | Not back by that alone. The app's own restore adds the links again (`EntryRestoreTests`, not run here); the trial has no restore |
| Word that has the reference deleted, then restored | Reference gone, not back until the next sync (read) | The reference stays stored with an owner that is gone, and is there again after the restore | Links deleted; as above |
| Two words merged by one; the other hides a link of the merged word, gives it a new one, and links it | No change for merging. Not run | No change for merging. With the writes of a liblcm merge imitated: the moved reference keeps the other person's edit. **What the other person added stays with the word that is gone**: its new reference, and the new link to it | The merge follows: the edit, the new link and the link to the word all go to the remaining word |

## Released data, and what is stored twice

- **Released already:** `ComplexFormComponent` (complex form, component word, optional meaning, order; `AddEntryComponentChange`, its delete, order and patch
  changes) and the complex form types on the word (`AddComplexFormTypeChange`, `RemoveComplexFormTypeChange`). They are in the oldest saved
  test data (`ChangeDeserializationRegressionData.legacy.verified.txt:217`) and in model version 0. **Not released:** variants, reversal entries, custom fields, on either side.
- **A and B store complex forms twice:** the released links and the reference (A `FwEntryRef`, B `EntryReference`, whose comment says that
  `Entry.Components` "repeats what FW Lite knows of it", `LcmEntity.cs:103-106`). A's README lists the double storing as a limit. Variants are only in the reference.
- **B elsewhere avoids it:** for texts that FW Lite has too, `Details` is empty while both have the same value (`LcmStore/README.md`, "A value is stored once"). That isn't done for components.
- **The fork stores a complex form once,** as the released link, and a variant once.

What happens when the two copies disagree:

| Situation | A | B |
|---|---|---|
| Someone removes a component and adds another in FW Lite | The link changes, the reference doesn't, on both devices (`FwLiteEditsItsCopy_TheReferenceStaysAsItWas`, run) | The same (run) |
| What brings them together | The next sync with FieldWorks. FW Lite's edit goes to FieldWorks first, then the record is overwritten from there (`FieldWorksDataService.cs:26-41`, read) | Opening the project with liblcm: what changed in FW Lite since the last time is applied to liblcm's object, then saved (`MiniLcmBridge.cs:43-71`, read). Until somebody opens it with liblcm, they stay different |
| Who wins | FieldWorks, after it took FW Lite's edit | FW Lite, for every change since liblcm last had the project. A save by liblcm sets FW Lite's copy to its own (`MiniLcmBridge.cs:20-37`, read) |
| Two devices make a circle, both copies written | The link that is later is refused, the reference keeps both (`ACircleInBothCopies_...`, run) | The same (run). On opening, liblcm would get FW Lite's version, without the later link (read) |

## Does the branch change what released apps store or read?

Compared with the commit both sides start from (fc50ac91), by the repository's own verified lists.

| | Trial (A and B) | Fork |
|---|---|---|
| `$type` names of changes removed or renamed | None of 69; 59 new | None of 69; 30 new |
| `$type` names of objects removed or renamed | None of 14; 20 new | None of 14; 6 new |
| JSON properties removed from released objects | None | None |
| Properties added to released objects | `Details` on `Entry`, `Sense`, `ExampleSentence`, `Translation`, `Picture`, left out while null | `CustomFields` on `Entry`, `Sense`, `ExampleSentence`; `VariantOf` and `Variants` on `Entry` |
| Model versions 0 to 2 | Unchanged | Unchanged |
| New model versions | 3 (A), 4 (`LcmObject`), 5 (B) | 3 to 10; custom fields 5, reversal entries 6, variants 4 |
| Released change types that are applied differently | None. The circle check of `AddEntryComponentChange` asks for each entry only once now, with the same result (read) | Several, through version 4, which replays from the start, `AddEntryComponentChange` among them. New links follow new rules, links from before keep the old ones |
| Serializer | `IObjectWithId` writes an unknown subclass as its nearest known type (`IObjectWithId.cs`) | Unchanged |

- **Apps that are out now:** by the comment in `LcmCrdtConfig.cs:64-69`, FW Lite up to v2026-10-28 can't sync a project that has a change type it doesn't know. That holds for every new change type, on both sides (read; no such build was run). It is why A is switched off by default.
- **Version numbers clash:** both sides use 3, 4 and 5 for different things. A database that was opened by a build of one side can't be opened by the other (argued from Harmony's rule that a stored version may not differ; not run).

## Can each side take the other's data later by adding only?

| | Trial takes the fork's | Fork takes the trial's |
|---|---|---|
| Names that both use | Only the reversal entry: the object `ReversalEntry`, its table, and `delete:ReversalEntry`. The shapes differ, so one needs another name. Checked over all new names | The same |
| C# names | `CustomFieldDefinition`, `CustomFieldType` and `ReversalIndex` mean different things. `FwSense.CustomFields` would hide the fork's `Sense.CustomFields`, with another type. Not stored names | The same |
| Custom field values | A new member beside `Details`, and new change types. A meaning stored with the fork's `CustomFields` is read, the member is skipped, and gone when the object is written again (run) | `Details` as a new nullable member, `EditFieldsChange` as a new type, `LcmProjectInfo` as a new entity. The other kinds of value fit beside `Texts` (earlier lab, `CustomFieldFormatRoomTests`). Texts would then be stored twice, or B's reader changed to take them from `Texts` |
| Ids of fields | Differ on the two sides (other namespace, and the type is in the fork's). They can be computed from each other's class, type and name, which both store | The same |
| Reversal entries | New entity under another name; what it holds can be computed from B's entries and index | `ReversalIndex` and its list are new entities. B's entry adds an owner that can be computed from writing system and parent, once an index has an id. Dates, name and description have no source in the fork's data |
| References / links | `Variant` is a new entity with new change types. Links can be computed from references; the other way loses which links are one reference, "show under", "listed in" and repeats | `EntryReference` is a new entity with new change types, beside the released links, as on the trial. Links alone don't say how they are grouped, so the data has to come from FieldWorks |
| Tried as code | No | Only prototypes on the earlier lab branches (members on links and in the value container) |

## Older apps

An app stores a change that it doesn't know as the server sent it, with names in camelCase, and applies it after its upgrade. Run by making a test
database look like such an app's (`RealUpgradeTests`, and the fork's `CustomFieldUpgradeTests` and `ReversalEntryUpgradeTests`); no older build was run.

- **Trial:** its Harmony package (0.2.1-rc.498) reads names with their case. B's upgrade throws, because `Fields` is missing; A's gives records without type and data.
- **Fork:** its own copy of Harmony reads names in any case (`HarmonyConfig.cs:112`), and all types end the same as on a device that knew them.
- With the names written as this Harmony wants them, A and B end the same too. So the difference comes from the Harmony version, not from the format.

## Whole project

- **A:** the branch's own check of the public sample project, FieldWorks to CRDT to a new FieldWorks project, was run: `RoundTripPreservesData`, 27,630 objects,
  **no differences except the creation and modification dates**, which it ignores by its own list. The part that writes FieldWorks is test code (`FieldWorksWriter`).
  Also `FieldWorksDataServiceTests` (5) against a real FieldWorks project.
- **B:** `WholeProjectTests` compares every object, but needs the unreleased liblcm. Not run. Its save reads everything back and fails if a field differs (`LcmStore/EntityStore.cs:483-518`, read).
- **Fork:** can't fill a new FieldWorks project from the CRDT alone; there is no such check. The sync leaves the FieldWorks file as it was when nobody edited anything (earlier lab, `03-attack.md`, not run again).

## What was run

| Where | Tests | Result |
|---|---|---|
| Trial | `StoredFormats` | 131 passed |
| Trial | Serialization, model versions, registration, `FieldWorksDataChangeTests`, `EditFieldsChangeTests` | all passed |
| Trial | `FieldWorksDataServiceTests`, `RoundTripPreservesData` (sample project), `Sena3SyncTests.SecondSena3SyncDoesNothing` | 7 passed |
| Fork | `StoredFormats`, serialization, model versions, registration, upgrade tests | 484 passed of 485, none failed |
| Fork | `ReversalEntrySyncTests.ImportAndEveryKindOfEdit`, `CustomFieldSyncTests.ChangesGoBothWays`, `MergeCustomFieldTests.ReversalEntries_LeadToTheRemainingMeaning` | 4 passed |

## Not tested

- Anything in `LcmStore`: loading, repairs, saving, merging in liblcm. Only read.
- A released older build, a downgrade, and a database of one side opened by the other.
- Merging on A. On B only the writes of a merge, as read from what liblcm does with references, not a real merge.
- Paragraph fields on any side. Sizes and speed of A and B.
- Moving items in a list while someone else adds one.
- The fork's variants through a sync with FieldWorks (existing tests, not run here).
