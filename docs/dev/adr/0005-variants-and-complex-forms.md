# ADR 0005: Stored format of variants and complex forms

Status: Accepted. What rests on the other design is provisional, see [Evidence](#evidence)

## Context

In FieldWorks, a word that is a variant or a complex form owns an **entry reference**: one object that names one or several other words or meanings in order, with types, a comment and choices about where it is shown. FW Lite stores one **link** for each pair of words. Released apps already store complex forms that way (`ComplexFormComponent`). Variants (`Variant`) are not released.

There were two unreleased designs for the rest: links for variants too, and **the typed-sense trial**, which stores the whole entry reference beside the links that exist.

The code for variants is on its own branches, not on every branch that has this record.

## Decision

1. **Variants are stored as links,** like complex forms. A link that would close a circle is refused when its change is applied, on every device in the same way.
2. **FieldWorks' references are not stored yet.** While there is a FieldWorks file it keeps them, and the sync leaves a reference whole unless somebody edits one of its links.
3. **References can be added later, beside the links, under these rules.** They bind everything stored from now on:
   1. **A link without a reference belongs to the worked-out one,** the reference that every device works out in the same way. For a complex form that is the word's one reference, which is where the sync puts such a link today. It is *not* a reference of its own.
   2. **Devices never store a worked-out reference.** Only the sync with FieldWorks stores one, and only with FieldWorks' own id.
   3. Older apps will add links without a reference for ever, so the first rule is permanent and not a migration.
4. **A reference will need a record of its own:** its id, its place among the word's references, and "show under" and "listed in" as ordered lists. Members on a link can't hold those: "show under" has its own order, and "listed in" can name a word that isn't a component.
5. New values follow the rule of [ADR 0003](0003-custom-fields.md): a new nullable member + a new change type + a model version. What copies, compares, merges, undoes and restores links has to know them too.

## Evidence

**The trial's code was not read.** A reconstruction from two summaries stood in for it. The rejections marked *provisional* below rest on that. What FieldWorks does, and what this design does, was measured.

On the variants branches:

- Circles: `ALoopClosedByTwoDevices_KeepsTheEarlierLink`, `OppositeLinksAddedOffline_KeepTheEarlierOneOnBothDevices`.
- The sync doesn't split a reference: `EditsThatChangeNothing_DontSplitTheRef`, `EditingOneLink_LeavesTheOtherAlone`.

Only on the lab branches `claude/lab-stored-formats` and `claude/lab-stored-formats-attack`, which are never merged:

- What links don't say: `OneReferenceWithTwoTargets_AndTwoReferencesWithOneEach_ReadAsTheSameLinks`, `TheOrderOfTheTargetsInOneReference_IsNotInTheLinks`, `WhereFieldWorksShowsAComplexForm_IsNotInTheLinks`, `TwoComplexFormReferencesOfOneEntry_ReadAsOneListOfComponents`, `OneComponentTwiceInAReference_IsOneLink`.
- Why a record is needed: `ShowUnder_HasAnOrderOfItsOwn_AndListedInNeedNotBeAComponent`.
- Stored links can be read by links that also name their reference: `Prototype_LinksStoredToday_AreReadByLinksThatAlsoNameTheirReference`.
- Why devices must not store what they worked out. With ids that each device makes up, one reference becomes two: `LinksFilledOnTwoDevices_WithAnIdEachDeviceMakesUp_SplitOneReferenceInTwo`. With computed ids, two references of FieldWorks become one: `AComputedIdThatADeviceStores_OverwritesTheTwoReferencesFieldWorksHas`. With the rules above both stay right: `WhenOnlyTheSyncWithFieldWorksStoresReferences_TheyStay_AndALinkAddedOfflineNamesNone`.

In the one public sample project, 3 variant references have one target each. Of 16 complex form references, 4 have two components, and in 3 "show under" isn't all components.

## The other design's arguments

- Grouping, order and "show under" are data, and links lose them. **True, and measured.** Nothing is lost while FieldWorks keeps its own copy, but without a FieldWorks file it would be. Decisions 3 and 4 are there for that day.
- One object for one FieldWorks object is simpler for liblcm.

## Considered and rejected

- **The reference as what is stored for variants now** (*provisional*). Complex forms are released as links, so there would be two shapes for one thing, or complex forms stored twice.
- **Repairing circles when liblcm opens the project** (*provisional*). It protects only what reads the project through liblcm.
- **Reserving `RefId`, an order, and yes/no members for "show under" and "listed in" on a link.** See decision 4. "Not said" couldn't mean yes either: the sync puts only the first component under "show under" when it makes a reference (read in the code, not run).

## Known weaknesses

- Types, comment and "hide" are on each link here and on the reference in FieldWorks. Links of one reference can come to differ, and there has to be a rule for writing them back.
- With two references on one word, nothing decides which one a new link joins.
- A project can't be handed to liblcm from the CRDT alone. "Later is soon enough" is the least certain part of this decision: both reviews put it at little better than even.
- Adding one link took 23 ms in a project of 20,000 words (one run of `TwentyThousandWordsTests.SizeAndTime`, lab branch). Not looked into.

## What would make us think again

- The trial's code refuses circles when a change is applied, and has rules for two people editing one reference. Then references for variants, which aren't released, would be the cleaner model.
- A project is to be kept without a FieldWorks file. Then the record of decision 4 comes first.
