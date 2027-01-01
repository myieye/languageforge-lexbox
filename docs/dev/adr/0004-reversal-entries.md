# ADR 0004: Stored format of reversal entries

Status: Accepted. What rests on the other design is provisional, see [Evidence](#evidence)

## Context

A reversal index lists words of another language, each leading to the meanings it stands for. In FieldWorks an index is an object with a writing system, a name, a description and its own list of parts of speech; it owns entries, which own subentries.

There were two unreleased designs: this one, and **the typed-sense trial**, which stores FieldWorks' objects as generic records with an owner, a field and a place, so that liblcm can later work on the same database.

The code is on the reversal branches, not on every branch that has this record.

## Decision

1. **An entry is one record** (`ReversalEntry`): writing system, parent, order, form, part of speech, and the ids of its senses. The link to a sense is stored only here.
2. **The index is not stored.** An entry finds its index by its writing system. In terms of the trial, the owner is the parent or else the index, and the place is the order, so nothing has to be converted if indexes are stored later.
3. **An entry gets no `IndexId`,** not even as a hedge. It would be a second answer to "which index?" that can disagree with the writing system. FieldWorks can have two indexes with one writing system, and FW Lite shows those as one.
4. **If a record for the index is ever added:**
   - Its id is computed from the writing system code, **normalized** first. Two spellings of one code are equal to FW Lite, but would give two ids.
   - It keeps FieldWorks' own ids as data, because there can be more than one and none of them can be the computed one.
   - The index's own parts of speech become a **new kind of record**, never `PartOfSpeech` with an extra member: every older app would list those among the project's parts of speech and let people give them to meanings.
   - New values follow the rule of [ADR 0003](0003-custom-fields.md): a new nullable member + a new change type + a model version.

## Evidence

**The trial's code was not read.** A reconstruction from two summaries stood in for the other two topics; for reversal entries nothing was reconstructed, and the trial's shape was taken as described. So the comparison is *provisional*. What was measured on this design stands for this design alone.

On the reversal branches:

- Every edit there and back, and two indexes with one writing system: `ReversalEntrySyncTests.ImportAndEveryKindOfEdit`, `.TwoIndexesWithTheSameWritingSystem_AreOneInFwLite`.
- Concurrent edits, moves, loops, deleted senses: `ReversalEntryChangeTests`. Older apps: `ReversalEntryUpgradeTests`.

Only on the lab branches `claude/lab-stored-formats` and `claude/lab-stored-formats-attack`, which are never merged:

- What isn't in a project: `AnIndexWithoutEntries_AndTheNameOfAnIndex_AreNotInTheProject`, `ThePartOfSpeechOfAReversalEntry_IsAnIdThatNothingInTheProjectExplains`.
- Why the code has to be normalized: `AnIdMadeFromAWritingSystemCode_DiffersForTwoSpellingsOfOneWritingSystem`.
- A record with a computed id that two devices make at once is one record: `ARecordWithAComputedId_MadeOnTwoDevicesAtOnce_IsOne_AndKeepsAnEditMadeBetween`. Tried on a custom field; no index record was built.

That older apps would mix up the parts of speech is argued, not tested.

## The other design's arguments

- An index is an object in FieldWorks, with a name, a description and dates. Without FieldWorks' own file those need a home. **Agreed,** and decision 4 says how they get one.
- One generic way to place an object under its owner works for everything FieldWorks has. It says the same as parent and order, less directly.

## Considered and rejected

- **Storing the index now** (*provisional*). FieldWorks keeps its name, description and parts of speech, and nothing in FW Lite needs them yet.
- **An `IndexId` on each entry, filled by the sync.** See decision 3.

## Known weaknesses

- The part of speech of an entry is an id without a name in FW Lite.
- An index without entries, and the name of an index, can't be seen in FW Lite.
- When an index gets another writing system, every one of its entries changes.

## What would make us think again

- FW Lite creates entries in a language that has no index yet. Then somebody has to say which index they go to, also when two devices do it offline. Store the index before that is released.
- A project is kept without a FieldWorks file.
