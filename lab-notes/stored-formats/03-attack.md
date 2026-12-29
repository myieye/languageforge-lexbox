# Stored formats: the attack on the recommendation

Lab note. A second reviewer, who wrote neither format and not the recommendation in `01-results.md`, tried to break it:
what would make each choice regrettable in two years? A list of what could go wrong was written before the judge's notes were
read (it is in the working notes, not here). The typed-sense trial's code could not be read in this session either, so nothing
below says anything about it. Attacks were run as code where that was possible.

## Verdict

| Topic | Does the recommendation stand? | Must change before a release | May wait |
|---|---|---|---|
| Custom fields | **Yes, with two additions.** The rule for later kinds holds through upgrade, downgrade and upgrade again | The definition must also say the **destination class** and the **list**, and a list must be able to change on a field that keeps its id (in the edit change, or in the id). Decide and pin the spelling of the name inside the id | Maps and changes for other kinds; definitions of other classes; apply rules for list items and paragraphs |
| Reversal entries | **Yes** for the entries. "The index can be added later with an id from the writing system" is only half tested and has three traps | Nothing in the stored entries. Do **not** add the proposed `IndexId` hedge | The index record, its own parts of speech (as a new kind of record, never as `PartOfSpeech`) |
| Variants and complex forms | **Yes for the links. "Later" is right only under one rule,** and the reserved members are not enough | Write the rule into the decision record now (below). Nothing in stored links | `RefId` and the rest. Not a yes/no for "show under" and "listed in": those need more |

Nothing found reverses a choice. Three things in `01-results.md` are wrong or too weak and are corrected below.

## What was run

New tests, all green, asserting what was measured:

- `LcmCrdt.Tests/StoredFormats/AttackOnLaterStepsTests.cs` (14 cases, two devices each)
- `FwDataMiniLcmBridge.Tests/CustomFieldTests.cs`: `AListFieldRemadeWithAnotherList_IsTheSameFieldToFwLite`, `WhatFieldWorksStoresOfAField_AndTheDefinitionDoesNot`
- `FwDataMiniLcmBridge.Tests/StoredFormats/EntryRefShapeTests.cs`: `ShowUnder_HasAnOrderOfItsOwn_AndListedInNeedNotBeAComponent`, `OneComponentTwiceInAReference_IsOneLink`

Prototype code that exists only on this lab branch and must never be released: `ComplexFormComponent.RefId` and `.ShowUnder`,
`LabSetEntryReferenceChange`, and a model version 7 that lists it.

Existing tests the judge listed as not run, run here:

- Whole real project there and back: `Sena3SyncTests.SecondSena3SyncDoesNothing` (import, sync, the FieldWorks file is byte for byte the same,
  no new commit) and `.FirstSyncOfCustomFields_BringsAllTextsAndLeavesFieldWorksAlone` (611 custom texts). **2 passed.**
  This shows that nothing is written to FieldWorks without an edit. It does not show a project rebuilt from CRDT alone: nothing can do that.
- Merge and undo with custom fields and variants: `MergeCustomTextsTests`, `MergeChangesTests.Undo*`, `.AVariant*`,
  `.AMeaningThatWasCombinedIntoOneOfItsVariant_KeepsTheLink`, `RandomMergeRestoreTests`. **130 passed.**

## Custom fields

**The rule "new kind = new nullable member + new change type + model version".** Tested on a real member with a real change
(`AnOlderAppThatEditsAFilledLink_IsUpgraded_Downgraded_AndUpgradedAgain_AndEndsLikeTheOtherDevice`; the member is on a link, the
mechanism is the one custom fields would use). A device with the older app stores the new change without applying it, edits the
same object, syncs, is upgraded, is downgraded, edits again while the other device writes the new member, and is upgraded again.
After each upgrade its stored snapshots are the same text as the other device's, and a full replay changes nothing. **The rule holds.**

Its limits, which the decision record should state:

- It is the older app's model-version bookkeeping that saves it: a downgrade regenerates everything, an upgrade replays what was skipped.
  The test imitates an older app by rewriting the database, as the existing upgrade tests do; no released build was run.
  An app from before that bookkeeping gets no protection. The branch that releases are cut from has model versions and keeps changes it
  doesn't know; whether every released build regenerates on a downgrade was not checked.
- `CustomFieldValues.Copy`, `Diff`, `All`, `GetReferences` and `RemoveReference` each name `Texts`. Every later kind has to be added to
  all five, and to the merge of custom texts, or it is dropped silently on copy, merge, undo and restore. Not a format question, but it is where the loss would come from.

**The definition is missing more than the list.** `WhatFieldWorksStoresOfAField_AndTheDefinitionDoesNot`: of what FieldWorks stores for a
field (class, name, type, destination class, label, help, list, writing system choice), the definition lacks the **destination class**
(`StText` for paragraphs, `CmPossibility` for list fields) and the **list**. FieldWorks needs both to make the field again, so "liblcm on
CRDT without a second conversion" needs both. The judge found the list only.

**"Not in the edit change: FieldWorks can't change it" is wrong in effect.** `AListFieldRemadeWithAnotherList_IsTheSameFieldToFwLite`:
a list field deleted and made again with the same name and another list between two syncs has the same id and the same definition in every
stored property, so the sync cannot notice. If the list is only in the create change, FW Lite keeps the first list for ever:
a create for a record that exists is ignored (`ARecordWithAComputedId_MadeOnTwoDevicesAtOnce_IsOne_AndKeepsAnEditMadeBetween`),
and the edit change would not carry it. Either the edit change carries list and destination class, or they are part of the id for
reference types, so that another list is another field (as another type already is). Both are stored for good, so this is decided now.
The same goes for a create that an older server writes without the list after release: it wins. So the member has to be there before any release writes a definition.

**The id.** Class, type and name is right for delete-and-remake: a field remade with the same three is the same field, and
existing tests cover its values. Two things to pin now, because ids of every type and class are already made by the bridge:

- The name is normalised (NFC) inside the id, and no test in the selections run here fails when that is removed (planted bug M2 below).
- The type inside the id is the bridge's spelling ("RA", "GenDate"). It needs one test that lists every spelling.

**A record with a computed id, deleted on one device while another makes it again** comes back as the second create wrote it
(`..._DeletedOnOneDeviceAndMadeAgainOnTheOther_ComesBackAsTheSecondWroteIt`). Fine for fields, which only the sync writes.

## Variants and complex forms

The step that `01-results.md` leaves unbuilt, filling the reference on links that are already stored, was built as a prototype and run on two devices:

| Case | Result |
|---|---|
| Each device gives the links it knows an id it makes up (`LinksFilledOnTwoDevices_WithAnIdEachDeviceMakesUp_SplitOneReferenceInTwo`) | Both devices end the same, and wrong: one reference with three components is two references |
| Each device stores an id computed from the complex form (`..._WithAnIdMadeFromTheComplexForm_StayOneReference`) | One reference |
| The sync with FieldWorks stores the two references FieldWorks really has, a device then stores the computed one (`AComputedIdThatADeviceStores_OverwritesTheTwoReferencesFieldWorksHas`) | The two references are one, on every device: the device overwrote what only FieldWorks knew |
| Only the sync with FieldWorks stores references; a link that names none is worked out when read (`WhenOnlyTheSyncWithFieldWorksStoresReferences_TheyStay_AndALinkAddedOfflineNamesNone`) | The references stay; the link added offline names none |

So the step can be made deterministic without converting stored links, **under this rule, which belongs in the decision record now:**

1. A link without a reference is not "a reference of its own" (as `01-results.md` says). It is in the reference every device works out the
   same way. For a complex form that is the entry's one reference, which is what the bridge does today when it writes such a link.
2. No device ever stores a worked-out reference. Only whoever holds FieldWorks' own data stores one, and only FieldWorks' own id.
3. Older apps will add links without a reference for ever, so rule 1 is permanent, not a migration.

What the reserved members (`RefId`, `Order`, two yes/no members) cannot hold, measured on liblcm:

- **"Show under" has an order of its own** and **"listed in" accepts an entry that is not a component**
  (`ShowUnder_HasAnOrderOfItsOwn_AndListedInNeedNotBeAComponent`). The judge's "subsets of the components in the case tested, so a yes or no on each link holds them" does not hold in general.
- **One component twice in a reference is one link** (`OneComponentTwiceInAReference_IsOneLink`).
- **The order of an entry's references** is nowhere, so with two references the one a new link joins is not decided.
- The bridge puts only the first component under "show under" when it makes a reference (read in the code, not run). So "not said" cannot mean yes for every link.

None of this is lost today, because FieldWorks keeps its own data. All of it means that the day there is no FieldWorks file, a reference
needs a record of its own beside the links (id, order among the entry's references, "show under" and "listed in" as ordered lists),
not only members on links. That can be added later, and the links stay as they are. The judge's 55% for "later is soon enough" is fair.

## Reversal entries

- **An index record keyed by writing system, made on two devices at once:** the pattern is the one custom fields use, and it holds
  (two creates are one record, an edit between them is kept). Not built for an index itself: a new kind of record needs a table.
- **Trap 1:** two spellings of one writing system code are equal to FW Lite and give two computed ids
  (`AnIdMadeFromAWritingSystemCode_DiffersForTwoSpellingsOfOneWritingSystem`). The id must be made from a normalised code.
- **Trap 2:** FieldWorks' own id of the index cannot be the computed one, and two FieldWorks indexes can share a writing system
  (existing `TwoIndexesWithTheSameWritingSystem_AreOneInFwLite`). So the record keeps FieldWorks' ids as data, and the proposed `IndexId`
  on each entry would be a second answer to "which index" that can disagree with the entry's writing system. Leave it out.
- **Trap 3, the index's own parts of speech:** they must become a new kind of record. As `PartOfSpeech` with an extra member, every
  older app would list them among the project's parts of speech and let people give them to senses. Argued, not tested.
- A patch of an entry's parent or senses is refused, and one of its writing system is allowed; the reader treats a parent in another index as none. No hole found.

## Do the judge's new tests notice a bug?

Four bugs planted one at a time in a separate checkout; the judge's 27 new tests in `LcmCrdt.Tests/StoredFormats` (without the 20,000 words), then 102 older ones
(`CustomFieldChangeTests`, `MiniLcmTests.CustomFieldTests`, `VariantChangeTests`).

| Planted bug | Judge's new tests | Older tests |
|---|---|---|
| M1: a text is applied to a field that isn't a text | **noticed** (4 cases of `ADefinitionOfAnyClassAndType...`) | noticed (1) |
| M2: the name is no longer normalised inside the id | not noticed | **not noticed** |
| M3: a new variant link loses "hide" | not noticed | noticed (1) |
| M4: a new definition loses its writing system choice | not noticed | noticed |

The judge's tests are about shape (what JSON reads as what), and say so. They are not a safety net for the apply rules, which the older
tests are. M2 is a real gap: an id that changes with the spelling of a name would make a second field on some devices.

## Marked provisional?

Checked every conclusion in `01-results.md` that rests on the trial: A1 to A7 are marked. Two that are marked **[stands]** should not be read as comparisons:
"every type fits by adding" and "can be added without converting" are true of the fork alone and say nothing about whether the trial does it better.
The comparison's "editing built, sync both ways" for reversal entries was already corrected by the judge.

## Not tested

- The trial's code, upstream issues and its notes.
- A released older build; older apps are imitated by rewriting a test database.
- A custom field kind other than text with a real apply rule (numbers, dates, list items, paragraphs).
- An index record and index parts of speech as real records.
- Writing a filled reference back to FieldWorks.
- The whole test projects with the lab prototype in place. Because the prototype adds a change type and a model version, three tests that list every
  change type fail on this branch, as they should: `UseChangesTests.ChangesIncludeAllExpectedChangeTypes`, `ChangeSerializationTests.RegressionDataUpToDate`
  and `.CanDeserializeLatestRegressionData`. The other 418 of that selection (with `Changes.ComplexFormTests`) pass.
