# Stored formats: results and recommendation

Read `00-before-testing.md` first (weights, best cases, predictions; committed before any test ran) and
`02-reconstruction-assumptions.md` (what is assumed about the typed-sense trial, whose code was not read).

Each conclusion is marked **[stands]** (true whatever the trial's code does) or **[provisional]** (until that code is read).

## Summary

| Topic | Chosen | Confidence |
|---|---|---|
| Custom fields | **Best of both:** the fork's stored shape and changes, with the trial's range made explicit: the list of a list field added to the definition before release, and one rule for every later type | 75% |
| Reversal entries | **Fork.** The index does not need to be an entity now, and can become one later by adding | 70% |
| Variants and complex forms | **Fork's links now; the entry reference beside them later, by adding.** Complex form links are already released, so they are in every answer | 70% for the links, 55% for "later is soon enough" |

No test showed the fork's format losing data that FieldWorks holds, and none showed it unable to grow by adding.
That is the veto question, and the fork passes it on all three topics. The trial may pass it equally: it was not testable here.

## New tests (all on this branch, all green; they assert what was measured)

`LcmCrdt.Tests/StoredFormats/CustomFieldFormatRoomTests.cs`, `LinkFormatRoomTests.cs`, `ReconstructedTrialFormatTests.cs`,
`TwentyThousandWordsTests.cs`; `FwDataMiniLcmBridge.Tests/StoredFormats/EntryRefShapeTests.cs`;
`FwLiteProjectSync.Tests/StoredFormats/ReversalIndexShapeTests.cs`.

Existing tests run again for this study, 166 passed: `CustomFieldChangeTests`, `CustomFieldUpgradeTests`, `MergeCustomTextsTests`,
`ReversalEntryChangeTests`, `ReversalEntryUpgradeTests`, `VariantChangeTests`, `Changes.ComplexFormTests`. Also
`CustomFieldSyncTests.ChangesGoBothWays`, `.AFieldRemadeInFieldWorksBeforeTheNextSync_LosesItsOldTexts`,
`ReversalEntrySyncTests.ImportAndEveryKindOfEdit`, `.TwoIndexesWithTheSameWritingSystem_AreOneInFwLite`.

## Custom fields

**Chosen: best of both.** Keep the fork's stored format: values in `CustomFields.Texts` on the object, keyed by field id;
one dedicated change per field and writing system; definitions as synced records with class and type as open strings.
Take from the trial its claim that every FieldWorks type and class must have a home, and make the home explicit now.

Evidence:

- **Every type fits by adding.** `TextsStoredToday_AreReadUnchangedByAContainerWithEveryFieldWorksType` and
  `ValuesOfEveryFieldWorksType_HaveAPlaceBesideTheTexts_AndTodaysAppStillReadsItsTexts`: a container with maps for numbers, dates,
  generic dates, one or many list items and paragraphs reads today's JSON unchanged, and today's app still reads its texts from the larger one. **[stands]**
- **Every class and type can have a definition today.** `ADefinitionOfAnyClassAndType_IsStoredAndSynced_AndTakesNoText`
  (allomorphs, notebook records, number, generic date, list fields, paragraphs, and a type name nobody knows yet):
  stored, synced, same after a full replay, and a text change aimed at it does nothing. **[stands]**
- **A gap found:** `ADefinitionOfAListField_HasNoPlaceForItsList`. The record and its create change say that a field is a list
  field and not which list. `Prototype_ACreateChangeStoredToday_IsReadByOneThatAlsoNamesTheList` shows the member can be added without converting. **[stands]**
- **Does the container drop unknown members? Yes.** `AKindThatTodaysAppDoesNotKnow_IsGoneOnceItWritesTheValuesAgain` and, in a real
  project, `ASnapshotWithALaterKind_LosesItAtTheNextEditOfThatObject`. **This is not a fault to fix with a catch-all member**
  (`Prototype_ACatchAllMember_KeepsAKindItDoesNotKnow` shows it would work): snapshots never travel between devices, and a snapshot
  must equal what a replay gives. An older app skips the change that carries the new kind, so a catch-all would keep data that its own
  replay can't produce. The lasting protection is the one `CustomFieldChangesStoredByAnOlderApp_AreAppliedAfterTheUpgrade` already
  shows: the older app keeps the change, and the upgrade replays it. So the rule is: **each later kind gets its own map, its own
  change type and a model version; nothing is ever added to the meaning of `Texts` or of the text change.** **[stands]**
  Not replayed, so not protected by that rule: the sync's record on the server, and a plugin or API client that sends values back.
  For those, a map that is missing must mean "not known", as `CustomFields` itself already does.
- Concurrent edits in one language and in two, delete against edit, a field remade as another type, an unknown field, moved and
  restored objects, merge: existing tests, all green (`EditsOfOneFieldOnTwoDevices`, `ASingleText_NeverHasTwoLanguages`,
  `ADeletedField_IgnoresEditsAndStartsEmptyWhenRemade`, `RemadeWithAnotherType_IsAnotherField`, `ValuesOfUnknownFields_AreIgnored`,
  `ADeletedSense_TakesEditsAndGivesThemBackWhenRestored`, `RandomEditsInAnyOrderOfArrival_EndLikeAFullReplay`, `MergeCustomTextsTests`). **[stands]** for the fork.
- liblcm on CRDT later: a text edit is the fork's change; other kinds are new changes; classes FW Lite has no object for
  (notebook records) need the trial's generic record anyway. No stored text is converted. **[stands]** as far as the fork's side goes.

Rejected:

- **Fork as it is:** the list of a list field would have to be added after release through a model version that invalidates the create change.
- **The trial's general change by property name** **[provisional, A1]**: if it carries a field's value whole, two people adding
  different languages keep one. The upstream design note itself leans to a dedicated change per type.
- **The trial's readable key** **[provisional, A4]**: no functional gain found, since the definition is in the same database; cost is under
  half a percent of size. Not a strong rejection: if the trial's code shows a reader that has no access to definitions, take the key.
- **Definitions inside the FieldWorks data instead of synced records** **[provisional]**: the fork's delete rule
  (a deleted field takes its values, on every device, once) leans on the definition being a record that values reference.

Known weaknesses: the id contains the type name as the bridge spells it ("RA", "GenDate"), so that spelling is permanent.
Only three classes' definitions are read from FieldWorks today (code, not format). Paragraph fields are only shown to fit as JSON; no apply rule was tried.

Think again if: the trial's change turns out to be per writing system and its whole-project round trip covers types the fork has no
map for yet; or a FieldWorks type turns up whose value can't be keyed by field id (none known).

Changes to make on the fork:

1. `CustomFieldDefinition` and `CreateCustomFieldDefinitionChange`: add `ListId` (nullable), read from FieldWorks for RA, RC and RS fields. Not in the edit change: FieldWorks can't change it.
2. Read definitions for every class FieldWorks allows custom fields on, not three, with `ValuesAreSynced` false. (Optional before release; nothing stored changes.)
3. Write the rule above into the ADR and beside `CustomFieldValues`: new kind = new nullable map + new change type + model version; a missing map means not known.

## Reversal entries

**Chosen: fork.** The entry (writing system, parent, order, form, part of speech, senses) maps one to one onto owner, field and place:
the owner is the parent or the index, the place is the order.

Does the index need to be an entity? **Not for anything stored today.** **[stands]**

- `AnIndexWithoutEntries_AndTheNameOfAnIndex_AreNotInTheProject` and `ThePartOfSpeechOfAReversalEntry_IsAnIdThatNothingInTheProjectExplains`:
  an empty index, an index's name, and the index's own part-of-speech list are not in the project. Nothing is lost by that today,
  because FieldWorks stays the owner and **on this branch FW Lite does not write reversal entries to FieldWorks**
  (`IMiniLcmWriteApi`: "only the sync with FieldWorks writes them"; the starting comparison says editing and two-way sync are built, which this branch does not show).
- It can be added later without touching stored entries: an entry finds its index by writing system, and FieldWorks itself can't tell two
  indexes of one writing system apart (existing `TwoIndexesWithTheSameWritingSystem_AreOneInFwLite`). A record with an id computed the
  same on every device is a pattern the fork already has (`TwoDevicesThatMakeTheSameField_Agree`). Not built or tested for an index.
- Deleted senses, loops, concurrent links, moves, older apps: existing tests, green.

Rejected: an index entity now **[provisional, A6]**. It becomes necessary on the day FW Lite creates entries (which index does a new entry
of a language without an index go to; what happens when the index's language changes while someone adds an entry offline) or
liblcm keeps the project in CRDT (name, description, part-of-speech list need a home). Then it is the trial's entity that should be taken.

Known weaknesses: the part of speech of an entry is an id without a name in FW Lite. A change of an index's writing system is a change of every entry.

Think again if: reversal editing ships in the same release as the format. Then add the entity first.

Changes to make: none to the stored format. Correct the comparison's "editing built, sync both ways". Optional hedge, 45 bytes an entry: a nullable `IndexId` on the entry and its create change, filled by the sync.

## Variants and complex forms

**Chosen: the fork's links, and the entry reference beside them later, by adding.**

Is FieldWorks's grouping and order recoverable from the links? **No.** **[stands]** `EntryRefShapeTests`:

- `OneReferenceWithTwoTargets_AndTwoReferencesWithOneEach_ReadAsTheSameLinks`
- `TheOrderOfTheTargetsInOneReference_IsNotInTheLinks`
- `WhereFieldWorksShowsAComplexForm_IsNotInTheLinks` ("show under" and "listed in")
- `TwoComplexFormReferencesOfOneEntry_ReadAsOneListOfComponents`

Nothing is lost by that today, because FieldWorks keeps its own and the bridge leaves a shared reference whole unless a link is really
edited (existing `VariantTestsSharedRef.EditsThatChangeNothing_DontSplitTheRef`, `EditingOneLink_LeavesTheOtherAlone`). It is lost the day
there is no .fwdata file. So the trial's best case is right about the goal. In the one public sample project: 3 variant references, all
with one target; 16 complex form references, one per entry, 4 with two components, **3 where "show under" isn't all components**. Small, but not zero.

Can it be added without converting? **Yes for reading** **[stands]**: `Prototype_LinksStoredToday_AreReadByLinksThatAlsoNameTheirReference`,
`Prototype_WithTheReferenceOnEachLink_OneReferenceWithTwoTargetsDiffersFromTwoReferences`. A link without a reference id is a reference
of its own. "Show under" and "listed in" were subsets of the components in the case tested, so a yes or no on each link holds them.
The step that fills them from FieldWorks was not built.

Why not the trial's reference as the stored unit **[provisional, A3, A5, A7]**: complex form links are released, so a reference would
be stored beside them, twice, which the comparison lists for the trial; and the fork refuses a circle when the change is applied
(`ALoopClosedByTwoDevices_KeepsTheEarlierLink`, `OppositeLinksAddedOffline_KeepTheEarlierOneOnBothDevices`), where a repair on open
protects only readers that run it.

Known weaknesses: types, comment and "hide" are per link in the fork and per reference in FieldWorks, so links of one reference can come to
differ and a rule is needed when they are written back. Until references are stored, a project can't be handed to liblcm from CRDT alone.
**Adding one link took 23 ms at 20,000 words** (2,000 links in 46 s); not looked into.

Think again if: the trial's code refuses circles at apply and has rules for concurrent edits of one reference; then storing variants
(unreleased on both sides) as references now is the cleaner model, and the cost is the fork's merge and undo code.

Changes to make: none to stored links before release. In the ADR, reserve `RefId`, `Order` (variants), and the two yes/no members, and state
that a link without `RefId` is its own reference. Look at the 23 ms.

## Size and time, 20,000 generated words (`TwentyThousandWordsTests.SizeAndTime`, one run, shared machine)

| Step | Time |
|---|---|
| Create 20,000 words with one sense | 18.8 s |
| One custom text on each sense, 500 changes a commit | 5.1 s |
| One custom text, as a user sets it | 0.01 s |
| 20,000 reversal entries, 500 a call | 3.7 s |
| 2,000 variant links, one a call | 46.0 s |
| 2,000 complex form components, one a call | 48.8 s |
| Replay the whole history | 21.2 s |

Database: 65.8 MB with the words, +30.7 MB for the custom texts (a second snapshot of each sense, 393 bytes), +29.4 MB for the
reversal entries (270 bytes a snapshot), +9.1 MB for 4,000 links (395 bytes each). A readable key would add 0.5 MB.
Size and speed decide nothing between the formats.

## Predictions

Right: P1, P2, P3, P5, P6, P9, P11. P7 right for reading stored links; the filling step isn't built. P4 and P10 are argued from
existing tests, not tested directly. P8 is true of the reconstruction only. P12 held, with reversal entries simpler than predicted.

## Not tested

- Anything in the trial's real code. Upstream issues and the trial's READMEs were not read; only two summaries of them.
- A whole real project there and back on the fork (the existing Sena 3 sync tests were not run here).
- Undo of custom field and link edits, and merge of words with variants (existing tests exist, not run here).
- Apply rules for numbers, dates, list items and paragraphs; only that their JSON fits.
- A downgrade of the app on one database followed by an upgrade.
- The attack by a second reviewer that the plan asks for before anything is built.
