# ADR 0005: Stored format of variants and complex forms

Status: Accepted

## Context

In FieldWorks, a word that is a variant or a complex form owns an **entry reference**: one object that names one or several other words or meanings in order, with types, a comment and choices about where it is shown. FW Lite stores one **link** for each pair of words. Released apps already store complex forms that way (`ComplexFormComponent`). Variants (`Variant`) are not released.

There were two unreleased designs for the rest: links for variants too, and **the typed-sense trial**, which stores the whole entry reference beside the links that exist. [ADR 0003](0003-custom-fields.md) says what the trial consists of.

The code for variants is on its own branches, not on every branch that has this record.

## Decision

1. **Variants are stored as links,** like complex forms. A link that would close a circle is refused when its change is applied, on every device in the same way.
2. **FieldWorks' references are not stored yet.** While there is a FieldWorks file it keeps them, and the sync leaves a reference whole unless somebody edits one of its links.
3. **References can be added later, beside the links, under these rules.** They bind everything stored from now on:
   1. **A link without a reference belongs to the worked-out one,** the reference that every device works out in the same way. For a complex form that is the word's one reference, which is where the sync puts such a link today. It is *not* a reference of its own.
   2. **Devices never store a worked-out reference.** Only the sync with FieldWorks stores one, and only with FieldWorks' own id. A device on which liblcm works on the database counts as FieldWorks here.
   3. Older apps will add links without a reference for ever, so the first rule is permanent and not a migration.
4. **When links and a reference disagree, there is one answer.** The links are what every app writes, so where both could say something, they win:
   1. A component of a reference counts while there is a link with the same two ends. It also counts if there never was one, such as in a loop that FieldWorks has. Only a link that was deleted or refused takes it out.
   2. A link that no reference names goes where the sync puts it today: a component into the word's first complex form reference, a variant into a reference of its own.
   3. The links give the order of the components. What has no link keeps its place, and so does a repeat.
   4. Types, comment and "hide" of a variant come from its links. A link that differs from the first one of its reference gets a reference of its own, as the sync does today.
   5. "Show under", "listed in" and the comment of a complex form come from the reference, without what no longer counts.
   6. References name words and meanings, and follow them when they are merged. They never name the id of a link: a link that is restored or added again has another one.
5. **A reference will need a record of its own:** its id, its place among the word's references, and "show under" and "listed in" as ordered lists. The trial's entry reference is that record. Members on a link can't hold those: "show under" has its own order, and "listed in" can name a word that isn't a component.
6. New values follow the rule of [ADR 0003](0003-custom-fields.md): a new nullable member + a new change type + a model version. What copies, compares, merges, undoes and restores links has to know them too.

## Evidence

The code of both designs was read and run through the same cases (`RealEntryReferenceTests` on the lab branch `claude/lab-stored-formats-real`, `ForkLinkCasesTests` on `claude/lab-stored-formats-real-fork`). Here "the trial" means both of its formats, unless one is named.

- **Two devices make a circle:** the trial stores both references. Here the later link is refused on both devices.
- **Somebody changes a component in FW Lite:** in the trial the link changes and the reference doesn't, until the next sync with FieldWorks or until liblcm opens the project (`FwLiteEditsItsCopy_TheReferenceStaysAsItWas`).
- **Two words are merged while somebody links the one that goes:** here the link follows to the word that stays. In the typed layer it stays with the word that is gone.
- **Two people add a component each, or write a comment in two languages:** the trial's FieldWorks copy keeps one, the typed layer and this design both.

**References can be added later** (`DoorOpenTests` on the lab branch `claude/lab-formats-door-open`: the trial's entry reference beside the links, and a real build from before it):

- The older build passes them on unchanged and has them after its upgrade: `TheOldApp_PassesTheLayerOnUnchanged_AndHasItAfterItsUpgrade`.
- Decision 4 gives the same answer on both devices, whoever edits first: `LinksAndReferencesThatDisagree_HaveOneAnswer` has twelve ways to disagree, among them a link that is deleted, moved, commented on or added again, a word that is restored, and a merge. `AComponentThatNeverHadALink_Counts_AndOneWhoseLinkWasRefused_DoesNot` is about loops, `RandomEditsOfOldAndNewApps_EndTheSame` about random histories.

On the variants branches:

- Circles: `ALoopClosedByTwoDevices_KeepsTheEarlierLink`, `OppositeLinksAddedOffline_KeepTheEarlierOneOnBothDevices`.
- The sync doesn't split a reference: `EditsThatChangeNothing_DontSplitTheRef`, `EditingOneLink_LeavesTheOtherAlone`.

Only on the lab branches `claude/lab-stored-formats` and `claude/lab-stored-formats-attack`, which are never merged:

- What links don't say: `OneReferenceWithTwoTargets_AndTwoReferencesWithOneEach_ReadAsTheSameLinks`, `TheOrderOfTheTargetsInOneReference_IsNotInTheLinks`, `WhereFieldWorksShowsAComplexForm_IsNotInTheLinks`, `TwoComplexFormReferencesOfOneEntry_ReadAsOneListOfComponents`, `OneComponentTwiceInAReference_IsOneLink`.
- Why a record is needed: `ShowUnder_HasAnOrderOfItsOwn_AndListedInNeedNotBeAComponent`.
- Stored links can be read by links that also name their reference: `Prototype_LinksStoredToday_AreReadByLinksThatAlsoNameTheirReference`.
- Why devices must not store what they worked out. With ids that each device makes up, one reference becomes two: `LinksFilledOnTwoDevices_WithAnIdEachDeviceMakesUp_SplitOneReferenceInTwo`. With computed ids, two references of FieldWorks become one: `AComputedIdThatADeviceStores_OverwritesTheTwoReferencesFieldWorksHas`. With the rules above both stay right: `WhenOnlyTheSyncWithFieldWorksStoresReferences_TheyStay_AndALinkAddedOfflineNamesNone`.

In the one public sample project, 3 variant references have one target each. Of 16 complex form references, 4 have two components, and in 3 "show under" isn't all components.

## The trial's arguments that hold

- Grouping, order, "show under", "listed in" and one component twice are data, and links lose them. **True, and measured.** Nothing is lost while FieldWorks keeps its own copy, but without a FieldWorks file it would be. Decisions 3 to 5 are there for that day.
- One object for one FieldWorks object is simpler for liblcm, and the typed layer merges edits of it item by item.

## Considered and rejected

- **The reference as what is stored for variants now.** Complex forms are released as links, so there would be two shapes for one thing, or complex forms stored twice. The trial stores them twice.
- **Leaving the two copies apart until liblcm opens the project,** as the trial does. Until then nobody can say which one is right.
- **Repairing circles when liblcm opens the project.** It protects only what reads the project through liblcm.
- **Reserving `RefId`, an order, and yes/no members for "show under" and "listed in" on a link.** See decision 5. "Not said" couldn't mean yes either: the sync puts only the first component under "show under" when it makes a reference (read in the code, not run).

## Known weaknesses

- Types, comment and "hide" are on each link here and on the reference in FieldWorks. Links of one reference can come to differ, and the sync then splits the reference (`EditingOneLink_LeavesTheOtherAlone`).
- An older app has one link for a component that is in two references, so removing it takes it out of both.
- **Two references for one link.** When the server and a device with liblcm each make the first reference for a new link at the same time, they are two. The trial computes the id from the word's id, so two such devices make the same one, but the server's reference has a random id. The server has to compute it in the same way before such a device exists. That changes nothing that is stored.
- A loop that FieldWorks has isn't read into links (`LinksInALoopOfEntries_ArentRead`), so FW Lite doesn't show it.
- A project can't be handed to liblcm from the CRDT alone. "Later is soon enough" is the least certain part of this decision, at little better than even.
- Adding one link took 23 ms in a project of 20,000 words (one run of `TwentyThousandWordsTests.SizeAndTime`, lab branch). Not looked into.

## What would make us think again

- A project is to be kept without a FieldWorks file. Then the record of decision 5 comes first: what links don't say can only be read from FieldWorks.
- FW Lite is to edit "show under", the grouping or the order of a variant's words.
