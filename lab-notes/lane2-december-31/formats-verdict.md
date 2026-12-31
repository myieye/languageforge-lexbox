# Stored formats: final verdict

Two unreleased, permanent (CRDT) formats exist for custom fields, reversal entries and variants / complex forms:
**the fork** (`claude/everything` at 61408af0, ADRs 0003 to 0005) and **the trial** (`lcm-typed-sense-trial` at 2fb43b2).
The trial holds two formats: **A**, a side record for each FieldWorks object (`FieldWorksData`), and **B**, typed
entities for liblcm (`Details`, `ILcmEntity`). The judge wrote neither side and read both. An earlier verdict was made
without the trial's code and carries no weight here. Facts marked _run_ are tests on two syncing devices, in both
orders and after a full replay, on the lab branches `claude/lab-stored-formats-real` (trial) and `-real-fork` (fork);
they are listed in `typed-sense-facts.md`. B's storage layer (`LcmStore`) needs an unreleased liblcm: it was read, not run.

## Weights

Fixed before any test or the earlier verdict was read: no loss and no surprise 30, lasts 25, room to grow 20, behaves
like LibLCM 10, simple to build on 10, size and speed 5. A criterion counts only for what a format **forecloses**.
What can be added later beside stored data weighs little. Being further built weighs nothing.

## What decides it

The trial is not a second shape for what FW Lite shows. By its own design:

- **B is a layer beside FW Lite's entities.** A field that FW Lite has is marked `[InFwLite]` and "only FW Lite's is
  stored" (`LcmStore/README.md:30`, `LcmDetails.cs:19`). Entry, sense and example keep their shape and get a `Details`
  beside it. Only classes that FW Lite has no entity for are pass-through entities (`EntityKind.cs`).
- **A is a one-way copy of FieldWorks**, off by default, with the _property_ as its unit. All custom fields of an
  object, or all references of a word, are one value, and the later edit replaces the earlier
  (`EditFieldWorksDataChange.cs:47`; its README says so).

So the split that the trial itself describes is the answer on all three topics: **the fork's format for what FW Lite
shows or edits, B's layer for the rest, each value stored once.** No stored data is converted to get there.

## Decision per topic (final)

|                                     | Custom fields                                                                                                                                                                                                                                                                                                                                                                                                       | Reversal entries                                                                                                                                                                                                                                                                                                      | Variants and complex forms                                                                                                                                                                                                                                                                                                                                                                                                          |
| ----------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Chosen**                          | Fork: definition records, and text values by field and writing system. Other kinds of value later                                                                                                                                                                                                                                                                                                                   | Fork's entry record. B's index entity and its lists beside it, later                                                                                                                                                                                                                                                  | Fork's links; complex form links are released and are in every answer. B's entry reference beside them, later                                                                                                                                                                                                                                                                                                                       |
| **Deciding evidence**               | Two people, two fields of one object: A loses the earlier, B and fork keep both (_run_). A type that an app doesn't know: B refuses the commit or skips the whole change (`FieldEdits.cs:190`, _run_), fork shows the definition and ignores the text. Field deleted against value edited: fork gone in both orders, A and B depend on the order (_run_). Fork: `RandomEditsInAnyOrderOfArrival_EndLikeAFullReplay` | Two people move two entries into each other: A and B store a circle that nothing repairs, and liblcm then loads neither entry (`LcmObjectReader.cs:17-22`, read); fork: the later move does nothing (`AMoveThatWouldMakeALoopDoesNothing`). B's place (owner, order) maps one to one onto the fork's parent and order | Two devices make a circle: A and B store both, fork refuses the later link on both devices (`ALoopClosedByTwoDevices_KeepsTheEarlierLink`, _run_). B keeps the released links and repeats the membership in the reference (`LcmEntity.cs:104`, `EntityKind.cs:279`); the copies differ until liblcm opens the project. A merge of words: fork's links follow it, B's leave the other person's link on the word that is gone (_run_) |
| **Rejected, and why**               | A for values: unit too coarse, restore loses them until the next sync. B's key: the type is a closed list inside every stored key (`CustomFields.cs:88`). B's definitions in one project record: the same eight facts as the fork's record                                                                                                                                                                          | A: one way, links of an entry are one value, a deleted parent deletes its subentries. B's entry as the only record: no loop rule, and FW Lite can't find entries by meaning                                                                                                                                           | The reference as the only shape for variants: complex forms stay links, so one FieldWorks class would have two shapes, or be stored twice                                                                                                                                                                                                                                                                                           |
| **The trial's arguments that hold** | Every FieldWorks type needs a home: B holds numbers, dates and list items today, the fork has only a rule for them. B merges texts per writing system, so the ADR's reason against "one general change" is true of A only                                                                                                                                                                                           | The index is a real object with a name, a description, dates and its own parts of speech; the fork has no place for it                                                                                                                                                                                                | Grouping, order, "show under", "listed in" and one component twice are data that links can't hold. B merges a reference item by item                                                                                                                                                                                                                                                                                                |
| **Known weaknesses**                | Two id schemes for fields until the layer uses the fork's ids. Paragraph fields have no value on either side                                                                                                                                                                                                                                                                                                        | Two indexes with one writing system are one. A new writing system for an index changes every entry. Nobody edits entries in FW Lite yet, so the rules are untried by users                                                                                                                                            | Types, comment and "hide" are per link here and per reference in FieldWorks. A loop that FieldWorks has isn't read into links (`LinksInALoopOfEntries_ArentRead`)                                                                                                                                                                                                                                                                   |
| **Think again if**                  | Something must read values without the definitions; or FW Lite is to edit numbers, dates or list items before the layer exists                                                                                                                                                                                                                                                                                      | FW Lite creates entries in a language without an index: store the index first                                                                                                                                                                                                                                         | A project is kept without a FieldWorks file before the reference record exists                                                                                                                                                                                                                                                                                                                                                      |
| **Confidence**                      | 80%                                                                                                                                                                                                                                                                                                                                                                                                                 | 70%                                                                                                                                                                                                                                                                                                                   | 75% for links; 60% that "later" is soon enough                                                                                                                                                                                                                                                                                                                                                                                      |

## What must change before a release

**In stored data: nothing, on any topic.** Everything the layer needs is there or can be added beside:

| The layer needs                                                                          | Source                                                                                                                                          | Free later?       |
| ---------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- | ----------------- |
| A field's class, name, type, destination class, list, label, help, writing system choice | Fork's definition record (`AllThatFieldWorksKeepsAboutAField_IsStoredOrLeftOutOnPurpose`)                                                       | Already there     |
| Values of other kinds; fields on classes FW Lite has no entity for                       | B's `Details.CustomFields`, or a new member and change                                                                                          | Yes               |
| The index of a top-level reversal entry                                                  | Its parent, else an index the layer names, else the index of its writing system                                                                 | Yes               |
| Index name, description, dates, own parts of speech                                      | B's `ReversalIndex`, `ItemList`, `ListItem`                                                                                                     | Yes, new entities |
| Reference id, order of variant targets, "show under", "listed in", repeats               | B's `EntryReference`                                                                                                                            | Yes, new entity   |
| `Details` on entry, sense, example                                                       | B's `editFields` changes. An older app stores a change it doesn't know and applies it after its upgrade (_run_, both sides, imitated older app) | Yes               |

**In writing, before the release** (about two hours; it fits):

1. ADRs 0003 to 0005: replace "the trial's code was not read" and every _provisional_ mark with what the code
   shows, and name B's layer as the way liblcm is added.
2. ADR 0003, rule for later kinds: a kind may live in the layer instead of in a new member, but in one place only.
   List items need a change per item: B replaces a list whole, so two people who each add an item keep one (_run_).
3. ADR 0004: write down the owner rule from the table. The trial's index is a typed entity, not a generic record.
4. ADR 0005, "devices never store a worked-out reference": B gives a reference that it makes the id of its word, and
   only when the word has none (`FwDataMiniLcmApi.cs:1664,1745`). Say that a device holding liblcm's data counts as
   FieldWorks. Two such devices that each make a word's first reference must end with one.

**For whoever joins the branches** (neither is released, so no stored data is hurt):

- Both call an entity `ReversalEntry`, and both use model versions 3 to 5 for different things. Whichever is released
  first keeps its names and numbers. B's reversal entry then becomes "FW Lite's entity plus `Details`", as its sense is.
- A's and B's copies of definitions, reversal entries and membership would store again what the fork stores. Leave
  them out, or mark the membership `[InFwLite]`: that is the cure for the one double storing B has today.

## Worth taking from the trial

- A save that reads everything back and fails if it differs from what liblcm saved (`EntityStore.Verify`).
- Item-level merge inside one general change, for the pass-through classes (`EditsOfDifferentPartsAreBothKept`).
- The type of a side record as a string, so an older app syncs later types (`ATypeFromALaterVersionIsKept`).
- A's whole-project comparison as a test tool, whichever format stores the data.

## The attack on this decision: what would be regretted in two years

- **The layer never comes.** Then every kind of value, the index and the reference need records of the fork's own.
  All additive, but the larger job, and this verdict will have postponed it.
- **The layer comes with membership stored twice.** A removed link or a circle is then in one copy and not in the
  other until liblcm opens the project. The likeliest regret; the cure is B's own rule and not the fork's to build.
- **Types per link on a reference with two targets** can come to differ, and the rule for writing them back is
  unwritten. This is sync behaviour, not stored shape. In the public sample project no variant reference has two targets.
- **The writing system as the identity of an index** is wrong for a project with two indexes in one language.
- **Reversal entries are the weakest verdict for the fork.** Nobody edits them in FW Lite on either side. The fork
  wins on its loop rule, on restore, and on FW Lite being able to query them, not on experience.

Choosing the trial's format now would help with none of these: each is about work that is added later either way.

## Not tested

- B's storage layer was not built or run. Where its code was unclear the reading most favourable to it was taken:
  that a field an older app doesn't know is replayed after the upgrade, as its comment says, and that what liblcm's
  reader leaves out does no harm.
- No released older build was run; older apps are imitated by rewriting a database. No project was rebuilt from
  CRDT alone on either side. The clash of model version numbers is argued, not run.
