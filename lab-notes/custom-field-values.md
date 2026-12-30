# Custom fields with numbers, dates and list items: design and what was measured

Lab branch, never merged. For a critic: attack the decisions under [The design](#the-design) first, they are ordered by how hard they are to take back.
"Measured" means a test on this branch shows it. "Read" means only the code was read. "Assumed" means neither.

## Verdict

- **The kinds beyond text have no request of their own.** Custom fields in general are clearly wanted. The team's own model lists numbers, dates and
  one or several list items, but the plan is to add types after text on request, and nobody has counted which types real projects use.
- **So: keep the design, don't release its permanent part yet.** What settles it costs nothing new: since text fields sync, the server has a
  `CustomFieldDefinition` for every custom field with its `Type`. A count per type, without names, says who is waiting.
- **If it is built: read-only, all four kinds together.** Lists carry most of the cost. Numbers and dates then add one change type.
- Paragraphs (`OA` with `StText`) are left out. They are text, and another design.

## How FieldWorks keeps them (measured with liblcm, `CustomFieldValueFacts`)

| Kind | In the file | Unusual |
| --- | --- | --- |
| `Integer` | `<Custom name="n" val="7" />` | An object without a value is written with `val="0"`. **0 and "nothing" can't be told apart** |
| `GenDate` | One number, `yyyymmddp`. p: 0 before, 1 exact, 2 about, 3 after. BC is negative | Empty is 0, so "before" with no date is also empty. Year only, month and year, and day and month without a year are all allowed. BC has only years. A number that is no date (month 13) loads, and then every read through liblcm's data access throws |
| `RA`, one item | `<objsur guid=… t="r" />` | **When the item is deleted, its id stays in the field for good.** From then on reading *and clearing* the field through liblcm's data access throws. The same when the item goes because the one above it was deleted |
| `RC`, several items | One `objsur` for each | A set: no order, no item twice. A deleted item is taken out. An id without an item can still come from a file joined out of two people's work, and then reading throws |

- Values load as they are in the file: the raw number, or the id. So reading the raw value never throws.
- Items can be nested. A field can use a list the project made (which nothing owns) or a built-in one. A new project has 34 lists, among them people and places.
- FW Lite already has six kinds of list items as objects with FieldWorks' ids: parts of speech, semantic domains, publications, complex form types,
  variant types and morph types. Usages, academic domains, people, places and all lists that a project makes are not in FW Lite.

## What the sync does with them today

- The definition arrives with its type and list, `ValuesAreSynced` is false, and the viewer lists the name. No value is read or written, so nothing is reported.
  FieldWorks' values stay as they are (existing test, byte for byte).
- **Lost today:** a word deleted in FW Lite, synced, and then restored in FW Lite comes back in FieldWorks without its numbers, dates and items.
  FW Lite never had them. (Measured by taking out the write below.)
- **A fault that is there today:** if a sense has the id of a deleted item in a single-item field, liblcm refuses to combine it with another. A merge made in
  FW Lite then isn't repeated in FieldWorks: the word that was merged comes back on both sides, with an error only in the log. No value was lost in the test.
  Seen on this branch in code that it doesn't change; not run on the branch it was cut from. Likely fix: take such ids out of liblcm's custom properties
  before `MergeObject`. Not tried.

## The design

### 1. FieldWorks owns the values, FW Lite keeps a copy

After both halves of a sync, FW Lite's numbers, dates and items are made equal to FieldWorks', the way `CopySenseParents` does it for subsenses.
It compares **with what FW Lite has now, not with the last sync's snapshot**. So:

- nothing in FW Lite can be mistaken for an edit, and no value of FieldWorks is ever cleared or replaced;
- no conflicts: FieldWorks decides, also when words are merged (it fills an empty number, date or item from the other word, and joins sets);
- a project that knew only the names gets everything with its next sync, and a copy that went wrong repairs itself.

FieldWorks is written in one case only: a **new** object that FW Lite creates there, which is what restoring a deleted word does.

| | Read-only first (chosen) | Editing at once |
| --- | --- | --- |
| Permanent part | The same change types | The same, and perhaps a marker for "may be edited" |
| Writes to FieldWorks | Only new objects | Every value. Must handle fields that throw when cleared |
| Old server, new app | Harmless: the app writes none of these changes | The server has to be updated first |
| Conflicts | None | Three-way comparison, and a rule for each kind |
| Screens | Text | Number field, date with precision and missing parts, tree picker |
| Cost of doing it later | A new `ValuesCanBeEdited` on the definition (both definition changes, new model version), or a server that only copies would undo edits | None |

So read-only does **not** make the stored format smaller. It makes it safer, because only one writer uses it.

### 2. Change types by the shape of the value, not one for each type and not one for all

| Change | For | Meaning |
| --- | --- | --- |
| `SetCustomFieldNumber:{Entry,Sense,ExampleSentence}` `(FieldId, Number?)` | Integer and GenDate | The later one wins. Null or 0 clears |
| `ChangeCustomFieldItems:{…}` `(FieldId, Add[], Remove[])` | One and several items | Edits of different items are both kept. In a single-item field the item added last stays, and removing one that was replaced does nothing |

Both ignore a field that is deleted, unknown, of another class or another type, as the text change does. An item that is deleted or unknown isn't added.

- **One change for all, with a value that differs by type,** was rejected. An older app keeps an unknown change *type* and applies it after its upgrade.
  A known type with content it can't read is another matter: that has stopped syncing before. And a whole list as one value loses one of two edits.
- **One for each FieldWorks type** (four) costs six more registered types and says nothing that the definition doesn't.
- `Add` and `Remove` aren't needed while only the sync writes. They are chosen now because this part can't change later.
- **Weakness:** a tool that reads `195002032` has to look at the definition to know that it is a date.

### 3. A date is stored as FieldWorks' own number

`GenDateNumber` reads it. Compared with liblcm for 200,000 numbers, valid or not: no difference (`OurReadingOfADate_IsThatOfLiblcm`).

- For: nothing can be lost or rounded, also not a damaged value; AD dates sort and filter as numbers.
- Against: not readable JSON. A record `{year, month, day, precision, bc}` would be. It needs its own change type, and a rule for numbers that are no date.
- BC dates sort by year the right way round, but the precision digit then counts backwards.

### 4. List items are objects of their own, with FieldWorks' ids

`ListItem(Id, ListId, ParentId, Name, Abbreviation)`, for all items of a list that a custom field of a word, sense or example uses. Values hold only ids.
**Descriptions aren't copied**, onto values or onto the item. An item of a list that FW Lite already has stays the object it is.

- A rename is one change however many words use it (measured).
- A deleted item is one change, and Harmony takes it out of every value, because `GetReferences` names the items (measured, also offline and in any order).
- If the item is created again with the same id, it doesn't come back in FW Lite's values by itself. The next sync brings what FieldWorks has.

| Alternative | Why not |
| --- | --- |
| Name copied onto each value | A rename would touch every word that uses it |
| The whole list as one record | **The strongest alternative.** One change type, order for free, no clash of ids. But deleting an item leaves ids behind in values, each rename sends the list again, and editing items later needs the other form after all |
| Only the items that are used | Fewer records, but they come and go, and a picker or filter needs them all |
| An id made from FieldWorks' id | No clash of ids. But values of built-in lists have FieldWorks' ids, so there would be two rules |

**The risk to attack:** Harmony allows an id for one kind of object only and refuses the commit otherwise (measured: `AnIdThatAnotherKindOfObjectHas`).
If a later version gives, say, people a type of their own, their ids may be taken by `ListItem`. Rule: such a list then stays `ListItem`, with more properties.
Two lists need a look: FW Lite reads only the top level of publications, and parts of speech of reversal indexes aren't in FW Lite's list, so both can become list items.
What a device does when such a commit *arrives by sync* wasn't tested.

### 5. Versions

- One new model version (9 here) lists all nine changes. No property is added to a definition, so the definition changes need no new version.
- `ValuesAreSynced` turns true for these fields. The viewer of the version before shows only text types, so it goes on listing the names (read, not run).
- Stored values of projects without such fields don't change: `Numbers` and `Items` are left out of the JSON when there are none (measured).
- **This bends rule 5 of ADR 0003,** where a missing member means "not known". Here it also means "none", and `ValuesAreSynced` says which.
  That is enough while nobody sends updates. Editing needs a decision first.
- An app from before keeps the changes and applies them after its upgrade (measured, by rewriting a database; no released build was run).
- An older server that meets these changes stops before it syncs (`ServerNeedsUpdateException`, read).

### 6. What comes later without a rewrite

- **Views:** `custom-<definition id>` is the field's id already.
- **Filters:** by number (`json_extract`), by date range (AD), by item (`json_each`, with the items below it through `ParentId`). Not built, not timed.
- **Search:** item names shouldn't go into the word index, because one rename would touch every word. A filter does it better.
- **0 in a number field:** show nothing. FW Lite can't know whether somebody typed 0, and neither can FieldWorks.
- **Order of items** isn't stored. A picker can sort by name. Adding it later is a new property, so a new model version.

## Measured on sena-3

Four fields added to all 1,725 senses, both list fields on a built-in list with 55 items: the first sync writes 6,959 changes in 2 to 7 s and none to FieldWorks,
the second writes nothing, and the .fwdata file is the same byte for byte. The FW Lite database grew from 21 to 32 MB, about 1.6 KB for each value.
That is the worst case, every sense with four values. Reading all values from FieldWorks took 38 ms. sena-3 itself has only text fields, so no real values were seen.

## Prototype

- Model: `CustomFieldValues.Numbers` and `.Items`, `ListItem`, `GenDateNumber`. Changes: `CustomFieldValueChanges.cs`.
- The copy: `CrdtCustomFieldApi.CopyFromFieldWorks`, called at the end of a sync and of both imports. Reading and the one write: `FwDataMiniLcmApi.CustomFields.cs`.
- Tests: `CustomFieldValueChangeTests` (15 cases), `CustomFieldValueSyncTests` (10 cases), one in `Sena3SyncTests`, and `CustomFieldValueFacts` (what liblcm does; most of it only prints).
- Four bugs were planted at once, and five tests failed: reading a deleted item, sending an item that FW Lite lacks, adding a deleted item, not writing to a restored word.
  A fifth, comparing names in a way that is never equal, was a real mistake of the first try: every sync wrote again. The tests that expect a second sync to do nothing found it.

**15 of 250 related tests in `LcmCrdt.Tests` fail here, and were left so.** 11 are inventories that ask for each new type to be added, or approved files to be renewed.
`ReferencesTests` asks for a reason for `ListItem.ListId`, and its helper can't fill the two new members (3 more). A real branch must settle all of them.
Two older tests that expect `ValuesAreSynced` to be false for dates and lists fail too, on purpose: `Import_BringsTheFieldsAndTheirTexts` and
`Definitions_AreReadAsFieldWorksHasThem`. Every other custom field test in the sync and bridge projects passes.
The rest of the test suites and the viewer's tests were not run, and there was no CI run.

## Not done or not known

- No screens, filters, or MiniLcm API: `NormalizeCustomFields` still drops the new members of what a user sends, and the API has no `GetListItems`.
- FieldWorks itself, Send/Receive, a real server and a phone. How FieldWorks shows 0, or a field with a deleted item, is assumed.
- Undoing a merge, a dry run after deletes, and an upgrade during a sync.
- Custom fields on allomorphs, pronunciations and other classes: no definitions of those are read at all.
- **The reviewed mark:** the first copy touches every word with such a value, so each reviewed word would need another check. Release it before the mark is in use, or decide that a copy doesn't count.
- **People:** a field on FieldWorks' list of people brings all names in that list to every device of the project. Only when a field uses that list, but it should be a decision.
- Should copying wait for a very large list? The biggest built-in one, semantic domains, is an object already.

## Questions for the critic

1. Item records or one record for each list?
2. Is one change for numbers and dates too clever?
3. Is it right to store 0 as nothing?
4. Would you rather have the missing members mean "not known" from the start, as ADR 0003 says?
5. Is there a reader of these values that has no definitions at hand?
