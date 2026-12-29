# Stored formats: weights, best cases and predictions, written before any test

Lab note, not product documentation. Two unreleased permanent (CRDT) formats exist for custom fields,
reversal entries, and variants / complex forms. The sides are called **fork** (the code on this branch)
and **typed-sense trial** (another branch). The judge wrote neither.

**Limit of this study.** The typed-sense trial's code was not available to the judge. Its behaviour is known
only from two summary documents. Wherever its behaviour is needed, a small *reconstruction* is built from
those summaries and labelled as such; every assumption is listed in `02-reconstruction-assumptions.md`.
A gap in what is known about the trial is never counted against it, and the fork gets no credit for being
further built: nothing is released on either side.

## Weights

Out of 100. Starting order was: no loss / no surprise, lasts, behaves like LibLCM, room to grow, simple to build on, size and speed.

| # | Criterion | Weight | Why this weight |
|---|---|---|---|
| 1 | No loss, no surprise: FieldWorks to CRDT and back; what two concurrent edits become | 30 | A stored format that loses data is wrong whatever else it does |
| 2 | Lasts: old apps beside new ones, later field types, unknown values | 25 | Stored changes can't be taken back, and old apps stay in use for years |
| 3 | Room to grow: liblcm on CRDT later without a second conversion of stored data | 20 | **Moved up from 4th.** It is the one criterion that can't be bought later: behaviour can be changed by new code, a stored shape can't |
| 4 | Behaves like LibLCM | 12 | **Moved down from 3rd.** Matters where users see a difference or the sync has to translate. Where the format can hold what LibLCM holds, behaviour is apply logic and can follow |
| 5 | Simple to build on: screens, search, history, plugins | 8 | Costs time, not data |
| 6 | Size and speed on a big project | 5 | Only decides if a format is unusable at 20,000 words; otherwise a tie-breaker |

A veto sits above the weights: a format that can't represent something FieldWorks stores **and can't be
extended to do so by adding** (new members, new change types, new entities) loses the topic, however it scores.

Already-released data is a fact, not a bonus: where released apps store something in a given shape,
that shape exists in every answer, and the only question is what is put beside it.

## Best case for each side

### Custom fields

**Fork.** Values are a map on the object they belong to, so move, copy, restore, merge and compare carry them
with no extra code. Each edit is a dedicated change for one field in one writing system, so two people editing
different languages both keep their text, and the apply rules (deleted field, single text, plain text) are
written once and tested in both arrival orders. Definitions are synced records that only FieldWorks can
change, with an id that every device and a directly opened FieldWorks project compute identically. Class and
type are stored as open strings, so an older app meets a newer type as an unknown name, not as a failure.

**Typed-sense trial.** A custom field is only useful if every kind FieldWorks has can live in it: numbers,
dates, generic dates, one or many list items, and fields on allomorphs and notebook records, not just three
kinds of text on three classes. The key of a value carries name, id and type, so stored JSON can be read and
checked without looking anything up, and a field remade as another type can never be read as the old type.
Definitions live with the rest of the FieldWorks data. The whole thing is proved by comparing every object of
a real project after a round trip, which is a stronger no-loss claim than any list of targeted cases.

### Reversal entries

**Fork.** A reversal entry is a small tree node with a form, a part of speech and an ordered list of senses.
People can edit it in the app today; seven changes have rules for concurrent edits, loops and deleted senses,
and the sync goes both ways. The index needs no record of its own because its language identifies it.

**Typed-sense trial.** The index is a real object in FieldWorks, with a name, a description, dates and its own
part-of-speech list. Storing it as an entity, and placing entries by the same owner / field / place triple
that liblcm uses for everything, means nothing about a reversal index is invented or lost, and liblcm can
load it without translation.

### Variants and complex forms

**Fork.** One link between two words is the thing people think about and edit, and it is the shape released
apps already store complex forms in. Two people adding links at once both keep theirs, a circle is refused at
the moment the change is applied, and merge, undo and moved senses are built on it. Nothing is stored twice.

**Typed-sense trial.** FieldWorks doesn't store links; it stores entry references: one object that holds an
ordered list of components, a second list saying under which of them the entry is shown, types, and a
comment. A format made of single links can't say which links were one reference, in what order, or where
the entry is shown, so a project can't be given back to liblcm from it. Keeping the reference whole is the
only way liblcm on CRDT can work without a second conversion.

## Predictions (to be marked right or wrong after testing)

| # | Prediction | Confidence |
|---|---|---|
| P1 | The fork's value container (`CustomFields.Texts`) can take the other types by adding maps and change types; no stored text has to be converted | 75% |
| P2 | The fork's definition record is *not* complete for list fields: it has nowhere to store which list a field points at | 70% |
| P3 | The fork's value container silently drops a member it doesn't know when an app that predates the member reads a snapshot and writes it again | 85% |
| P4 | P3 does no harm in normal sync, because snapshots never travel between devices; it harms only a downgrade on one database, and the sync record | 60% |
| P5 | The fork handles a field deleted and remade as another type, delete against edit, and same-field edits in one and in two languages without loss (existing tests) | 90% |
| P6 | FieldWorks's grouping and order of entry references is not recoverable from the fork's links: two different FieldWorks shapes give the same links | 85% |
| P7 | The grouping can be added to the fork's links later by adding optional members, without converting stored links | 65% |
| P8 | A reconstruction that keeps a whole reference as one list and checks circles only on open lets two devices build a circle that both store | 70% (and says little about the real code) |
| P9 | A reversal index doesn't need to be an entity for anything FW Lite shows today, but the index's own part-of-speech list has no home in the fork's format | 75% |
| P10 | An index entity can be added later with an id made from the writing system, without touching stored entries | 70% |
| P11 | Size: opaque-id keys are smaller than readable name/id/type keys, by less than 15% of snapshot size at 20,000 words; neither is a deciding difference | 60% |
| P12 | Final answers: custom fields = best of both; reversal entries = fork plus a reserved way to add the index; variants and complex forms = best of both (links, plus the reference identity beside them) | 55% |

## What would change the method

If a prediction that favours the fork fails, that failure is reported first. If a conclusion rests on an
assumption about the trial's code, it is marked *provisional until that code is read*.
