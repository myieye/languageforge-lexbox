# ADR 0004: Stored format of reversal entries

Status: Accepted. Of the three records this is the least certain one

## Context

A reversal index lists words of another language, each leading to the meanings it stands for. In FieldWorks an index is an object with a writing system, a name, a description and its own list of parts of speech; it owns entries, which own subentries.

There were two unreleased designs: this one, and **the typed-sense trial**, which has a typed record for the index and one for each entry, both with an owner, a field and a place, so that liblcm can later work on the same database. [ADR 0003](0003-custom-fields.md) says what the trial consists of.

The code is on the reversal branches, not on every branch that has this record.

## Decision

1. **An entry is one record** (`ReversalEntry`): writing system, parent, order, form, part of speech, and the ids of its senses. The link to a sense is stored only here.
2. **The index is not stored.** An entry finds its index by its writing system. In terms of the trial, the owner is the parent or else the index, and the place is the order, so nothing has to be converted if indexes are stored later. **The rule for the owner then is:** its parent; else the index that a later record names for it, as long as that index has the entry's writing system; else the index of its writing system. So the writing system decides, because it is what older apps write.
3. **An entry gets no `IndexId`,** not even as a hedge. It would be a second answer to "which index?" that can disagree with the writing system. FieldWorks can have two indexes with one writing system, and FW Lite shows those as one.
4. **If a record for the index is ever added:**
   - The trial's record is the shape for it. It has the name, the description, the dates and the writing system.
   - An index that comes from FieldWorks has FieldWorks' own id, so two indexes with one writing system are two records.
   - An index that FW Lite makes, for a language that has none, gets an id computed from the writing system code, **normalized** first. Two spellings of one code are equal to FW Lite, but would give two ids. FieldWorks can later have another index for that language, so the sync has to join them.
   - The index's own parts of speech become a **new kind of record**, never `PartOfSpeech` with an extra member: every older app would list those among the project's parts of speech and let people give them to meanings.
   - New values follow the rule of [ADR 0003](0003-custom-fields.md): a new nullable member + a new change type + a model version.

## Evidence

The code of both designs was read and run through the same cases (`RealReversalTests` on the lab branch `claude/lab-stored-formats-real`, `ForkReversalCasesTests` on `claude/lab-stored-formats-real-fork`).

- **Two people move two entries into each other:** both of the trial's formats store a circle. Nothing repairs it, and what liblcm reads then has neither entry (read, not run). Here the later move does nothing.
- **A parent is deleted:** in the trial's FieldWorks copy the subentries are deleted too. Here they stay, and show at the top.
- **A meaning is deleted and restored:** the FieldWorks copy lost the link until the next sync. The typed layer and this design still have it.
- **Two people edit two languages, or each link a meaning:** the FieldWorks copy keeps one, the typed layer and this design both.
- **An index record can be added later:** a build from before it passes it on unchanged and has it after its upgrade (`TheOldApp_PassesTheLayerOnUnchanged_AndHasItAfterItsUpgrade` on the lab branch `claude/lab-formats-door-open`).

On the reversal branches:

- Every edit there and back, and two indexes with one writing system: `ReversalEntrySyncTests.ImportAndEveryKindOfEdit`, `.TwoIndexesWithTheSameWritingSystem_AreOneInFwLite`.
- Concurrent edits, moves, loops, deleted senses: `ReversalEntryChangeTests`. Older apps: `ReversalEntryUpgradeTests`.

Only on the lab branches `claude/lab-stored-formats` and `claude/lab-stored-formats-attack`, which are never merged:

- What isn't in a project: `AnIndexWithoutEntries_AndTheNameOfAnIndex_AreNotInTheProject`, `ThePartOfSpeechOfAReversalEntry_IsAnIdThatNothingInTheProjectExplains`.
- Why the code has to be normalized: `AnIdMadeFromAWritingSystemCode_DiffersForTwoSpellingsOfOneWritingSystem`.
- A record with a computed id that two devices make at once is one record: `ARecordWithAComputedId_MadeOnTwoDevicesAtOnce_IsOne_AndKeepsAnEditMadeBetween`. Tried on a custom field, not on an index.

That older apps would mix up the parts of speech is argued, not tested.

## The trial's arguments that hold

- An index is an object in FieldWorks, with a name, a description, dates and its own parts of speech. Without FieldWorks' own file those need a home. **Agreed,** and decision 4 says how they get one.
- One way to place an object under its owner works for everything FieldWorks has. It says the same as parent and order, less directly.

## Considered and rejected

- **The trial's record as the only one for an entry.** It has no rule against circles. The trial's typed layer is better with entries only in that it knows their index.
- **Storing the index now.** FieldWorks keeps its name, description and parts of speech, and nothing in FW Lite needs them yet.
- **An `IndexId` on each entry, filled by the sync.** See decision 3.

## Known weaknesses

- Nobody edits reversal entries in FW Lite yet, in either design. So the rules for edits at the same time are tested, but not tried by people.
- Two indexes with one writing system are one here. Which entry is in which is only in FieldWorks.
- Both designs call their record `ReversalEntry`. Whichever is released first keeps the name, and the other one becomes an addition to it.
- The part of speech of an entry is an id without a name in FW Lite.
- An index without entries, and the name of an index, can't be seen in FW Lite.
- When an index gets another writing system, every one of its entries changes.

## What would make us think again

- FW Lite creates entries in a language that has no index yet. Then somebody has to say which index they go to, also when two devices do it offline. Store the index before that is released.
- A project is kept without a FieldWorks file.
