# Permanent formats of the combined branch: one last audit

What this work adds that will be stored for good, looked at as a whole. Base: `claude/lab-batch24-final` against `develop`,
plus `claude/lab-batch25-lane3` (default view, read-only fields), which was read but is not merged into this branch.

**Changed since (branch `claude/lab-formats-2`):** D1, R1 and D2 are done. A mark that is taken away says `"Removed":true`, the parent of a
sense is `SetParentChange:Sense` with `ParentId`, and a missing member of `EditCustomFieldDefinitionChange` means unchanged, while a null `Help`,
`DestinationClass` or `ListId` means none. The tables below show the new forms; the findings are kept as they were written.
The two id recipes (R7) and the `custom-` key (R3) stay as they are.

**Result: nothing must change before release.** No history was found in which a stored format loses data, stops a sync,
or can't grow by adding. Six things are worth changing while renaming is still free, and one rule is worth writing down.

Model versions 3 to 10 are all unreleased (`develop` ends at 2). Their numbers become permanent with the first release that
contains them, and a release can only contain a version together with all lower ones. This audit can't say which release each
feature goes into; the "Version" column gives the model version instead.

## How to read the table

- **Older app**: an app whose latest model version is lower. For a change type it doesn't know it keeps the JSON as it came
  (`OpaqueChange`), sends it on, doesn't apply it, and replays it after its update because the type is listed in a model version.
- **Replay**: what the change or object does when a merge, delete, undo of a merge or move of the thing it names arrives, before or after it.
- Every change also has `EntityId`. Reading is by property name without case; members a later app adds on the change itself are kept
  (`Change.ExtensionData`), members inside a nested object are dropped.

## 1. Change types

| `$type` | Example | Written by | Older app | Replay after merge, delete, undo, move | Version |
|---|---|---|---|---|---|
| `CreateEntryChange` (changed) | `{"$type":"CreateEntryChange","LexemeForm":{"en":"a"},"EntityId":"…"}`; `"HomographNumber":0` as before, other numbers only from an import | app, import | reads and stores it exactly as before | number worked out in the replay (`NumberHomographChange`, emitted) for changes authored at version 4 or later | 4 |
| `CreateSenseChange`, `AddSemanticDomainChange`, `ReplaceSemanticDomainChange` (changed) | payload unchanged, but new ones carry a domain without `Description` | app, sync | reads it; its copy on the sense has no description | copies the domain as it is now, not the payload; entry id follows merges | 4 |
| `CreateVariantTypeChange` | `{"$type":"CreateVariantTypeChange","Name":{"en":"Dialectal"},"EntityId":"…"}` | sync, import, project template | opaque | plain create | 4 |
| `jsonPatch:VariantType`, `delete:VariantType` | `{"$type":"delete:VariantType","EntityId":"…"}` | sync | opaque | delete removes the type from every link (`RemoveReference`) | 4 |
| `AddVariantChange` | `{"$type":"AddVariantChange","VariantEntryId":"…","MainEntryId":"…","MainSenseId":null,"Types":[{"Id":"…"}],"HideMinorEntry":false,"Comment":{},"EntityId":"…"}` | app, sync | opaque | both ends follow merges and come back with an undo; a missing or deleted end, a repeat or a loop creates the link deleted; a link to a sense takes the sense's current entry | 4 |
| `jsonPatch:Variant`, `delete:Variant` | `{"$type":"jsonPatch:Variant","PatchDocument":[{"op":"replace","path":"/HideMinorEntry","value":true}],"EntityId":"…"}` | app, sync | opaque | used for the comment and `HideMinorEntry` | 4 |
| `AddVariantTypeChange`, `RemoveVariantTypeChange` | `{"$type":"AddVariantTypeChange","VariantTypeId":"…","EntityId":"…"}` | app, sync, inside `Edits` of a merge | opaque | a deleted type isn't added; add is idempotent | 4 |
| `Merge:Entry`, `Merge:Sense` | `{"$type":"Merge:Entry","IntoId":"…","CombinedSenses":[{"SenseId":"…","IntoId":"…"}],"Included":["…"],"Edits":[{"$type":"jsonPatch:Sense","PatchDocument":[…],"EntityId":"…"}],"EntityId":"…"}`; the last three are left out when empty | app, sync (`MergeSync`) | opaque, also when only one of the `Edits` is unknown to it | does nothing if the target is gone or merged itself, if something else was merged in that the author didn't know, or if links would loop; everything it moves is emitted, so worked out again on each replay | 4 |
| `UndoMerge:Entry`, `UndoMerge:Sense` | `{"$type":"UndoMerge:Entry","IntoId":"…","Included":["…"],"Edits":[…],"EntityId":"…"}` | app | opaque | only undoes the merge into `IntoId`; brings back what that merge moved and is still there | 4 |
| `DeleteWithMerged:Entry`, `DeleteWithMerged:Sense` | `{"$type":"DeleteWithMerged:Entry","Included":["…"],"EntityId":"…"}` | app, sync | opaque: **the entry stays until the update** | merges it doesn't name are undone | 4 |
| `MoveSenseToEntryChange`, `CreateExampleSentenceChange`, `MoveExampleSentenceToSenseChange`, `CreateCommentThreadChange` (changed, same JSON) | unchanged | app | reads and applies as before | the target follows merges and comes back with an undo | 4 |
| `CreateCustomFieldDefinitionChange` | `{"$type":"CreateCustomFieldDefinitionChange","Class":"LexSense","Type":"MultiUnicode","Name":"Etymology2","Label":"Etymology 2","Help":null,"WsSelector":-1,"DestinationClass":null,"ListId":null,"ValuesAreSynced":true,"EntityId":"…"}` | sync and import only | opaque | on a deleted field: brings it back without values | 5 |
| `EditCustomFieldDefinitionChange` | `{"$type":"EditCustomFieldDefinitionChange","Label":"…","Help":null,"WsSelector":-1,"DestinationClass":null,"ListId":null,"ValuesAreSynced":true,"EntityId":"…"}` | sync only | opaque | sets what it has, a missing member means unchanged. The sync always writes all six, so the later one wins as a whole | 5 |
| `delete:CustomFieldDefinition` | `{"$type":"delete:CustomFieldDefinition","EntityId":"…"}` | sync only | opaque | removes the field's values from every object, on every device | 5 |
| `SetCustomFieldText:Entry`, `:Sense`, `:ExampleSentence` | `{"$type":"SetCustomFieldText:Sense","FieldId":"…","Ws":"en","Text":{"Spans":[{"Text":"x","Ws":"en"}]},"EntityId":"…"}`; null or empty `Text` clears | app, sync, inside `Edits` | opaque | nothing if the field is deleted, of another class or not text; a deleted object takes it and has it when restored; merge: `CustomTextMerge` | 5 |
| `CreateReversalEntryChange` | `{"$type":"CreateReversalEntryChange","WritingSystem":"en","Form":{"en":"house"},"ParentId":null,"Order":1,"PartOfSpeechId":null,"SenseIds":["…"],"EntityId":"…"}` | sync, import | opaque | parent dropped if it would loop; ids of deleted senses are kept | 6 |
| `jsonPatch:ReversalEntry`, `delete:ReversalEntry`, `SetOrderChange:ReversalEntry` | `{"$type":"SetOrderChange:ReversalEntry","Order":2.5,"EntityId":"…"}` | sync | opaque | a patch may not touch `ParentId` or `SenseIds` | 6 |
| `SetParentChange:ReversalEntry` | `{"$type":"SetParentChange:ReversalEntry","ParentId":"…","EntityId":"…"}` | sync | opaque | nothing if it would put the entry below itself | 6 |
| `AddReversalSenseChange`, `RemoveReversalSenseChange` | `{"$type":"AddReversalSenseChange","SenseId":"…","AfterSenseId":null,"EntityId":"…"}` | app, sync | opaque | the sense id is not followed through a merge of senses, on purpose: FieldWorks repoints its own link and the next sync brings that (`MergeSyncTests.ReversalEntries_GoAlong`); until then the link stays on the merged sense | 6 |
| `SetReviewMarkChange` | `{"$type":"SetReviewMarkChange","EntryId":"…","Seen":["<commit id>",…],"EntityId":"<ReviewMark.IdFor(entry)>"}`; `{…,"EntryId":"…","Removed":true,…}` takes the mark away | app | opaque | later one wins, but a mark that saw less doesn't replace one that saw more, and one without a readable `Seen` saw nothing: the word needs another check; the mark stays with the id of the entry it was made for, also after a merge | 7 |
| `SetParentChange:Sense` | `{"$type":"SetParentChange:Sense","ParentId":"…","EntityId":"…"}` | sync only | opaque | sets the copy as given; readers ignore a parent that is deleted, elsewhere or in a loop | 8 |
| `SetViewAssignmentChange` (lane 3) | `{"$type":"SetViewAssignmentChange","ViewId":"FieldWorks","EntityId":"7a82333b-75cd-41cc-ace5-1a9652551cb8"}` | app (managers) | opaque | later one wins; a deleted view counts as none | 9 |
| `CreateCustomViewChange`, `EditCustomViewChange` (lane 3, changed) | adds `"ReadOnlyEntryFields":["lexemeForm"]`, `ReadOnlySenseFields`, `ReadOnlyExampleFields`; left out means unchanged | app | knows the type: applies the rest, keeps the three members and sends them on | version 10 lists both types again, so the upgrade replays them | 10 |

Not stored, so not formats: everything in `LcmCrdt/Changes/Dynamic` and Harmony's `RemoveReferenceChange`.
They have no `$type`. Changing what they do is a major model version.

### What an older app stores for a change that it knows

It reads the change, and stores what it read. Real builds, as separate processes, December 30, with one change that has every member and one with as few
as possible for each of the 69 types that `develop` knows (99 changes; also enums, dates with ticks and an offset, and every property of a rich text). No fixed list has a new value:

| Build | Same | Different |
|---|---|---|
| `develop`, December 23 | all | |
| `develop`, November 30, before it kept members it doesn't know (Harmony #178) | 67 types | `CreateCustomViewChange`, `EditCustomViewChange`: the three `ReadOnly…` lists are lost for good |

- A member that a build doesn't know is kept since December 1, on the change itself only. So don't leave out a member that `develop` needs, and don't give a missing one a new meaning.
- `null` for a number that it knows, or a new enum value, stops the sync of a `develop` build.
- Changes emitted by reactions aren't stored, so no app can rewrite them.
- `LcmCrdt.Tests/OldBuild` guards this, and says how to renew the stored set.

## 2. Objects in snapshots and tables

| Object or property | Example | Notes | Version |
|---|---|---|---|
| `Variant` | `{"$type":"Variant","Id":"…","DeletedAt":null,"VariantEntryId":"…","VariantHeadword":"a","MainEntryId":"…","MainSenseId":null,"MainHeadword":"b","Types":[{"Id":"…"}],"HideMinorEntry":false,"Comment":{}}` | headwords are copies kept by reactions; `DroppedByMerge` only written when true | 4 |
| `VariantType` | `{"$type":"VariantType","Id":"…","Name":{"en":"Dialectal"},"DeletedAt":null}` | | 4 |
| `Entry.Merged`, `.FromMerged`, `.MergedHere`; the same on `Sense` | `"Merged":{"IntoId":"…","CommitId":"…","Moved":[{"Id":"…","Order":2,"IsTarget":false}]}`, `"FromMerged":{"<item id>":["<merged id>"]}`, `"MergedHere":["…"]` | only in snapshots, left out when null, not in the API, the project snapshot or the tables | 4 |
| `ComplexFormComponent.FollowedSenseFrom`, `.DroppedByMerge` | `"FollowedSenseFrom":"…"` | only in snapshots, left out when default | 4 |
| `Sense.SemanticDomains[].Description` | `{}` in new snapshots | older snapshots still have the text | 4 |
| `CustomFieldDefinition` | `{"$type":"CustomFieldDefinition","Id":"…","DeletedAt":null,"Class":"LexSense","Type":"MultiUnicode","Name":"Etymology2","Label":"Etymology 2","Help":null,"WsSelector":-1,"DestinationClass":null,"ListId":null,"ValuesAreSynced":true}` | class, type and selector are FieldWorks' own spellings, open strings and numbers | 5 |
| `Entry.CustomFields`, `Sense.`, `ExampleSentence.` | `"CustomFields":{"Texts":{"<field id>":{"en":{"Spans":[{"Text":"x","Ws":"en"}]}}}}` | null means not known, `{"Texts":{}}` means none; field ids are in the snapshot's references | 5 |
| `ReversalEntry` | `{"$type":"ReversalEntry","Id":"…","DeletedAt":null,"WritingSystem":"en","ParentId":null,"Order":1,"Form":{"en":"house"},"PartOfSpeechId":null,"SenseIds":["…"]}` | no references on purpose; table `ReversalEntrySense` is filled by triggers | 6 |
| `ReviewMark` | `{"$type":"ReviewMark","Id":"…","DeletedAt":null,"EntryId":"…","Seen":["…"],"CommitId":"…","ReviewedAt":"…","AuthorId":"…","AuthorName":"…"}` | never deleted; who and when are copied from the commit | 7 |
| `Sense.ParentSenseId` | `"ParentSenseId":"…"` | left out when null; not a reference | 8 |
| `ViewAssignment` (lane 3) | `{"$type":"ViewAssignment","Id":"7a82333b-75cd-41cc-ace5-1a9652551cb8","DeletedAt":null,"ViewId":"<view id, FwLite or FieldWorks>"}` | found by id only | 9 |
| `CustomView.*Fields[].IsReadOnly` (lane 3) | `{"FieldId":"lexemeForm","IsReadOnly":true}` | left out when false | 10 |
| Snapshot `References` | ids, and for entries the homograph keys | a key is the first 16 bytes of SHA-256 of the key text, stored as an id (`LookupKey`) | 4 |

Snapshots are a cache: every one of these can be rebuilt from the changes, and each feature's version rebuilds what it must.

## 3. Ids and keys made from other data

| What | Rule | Notes |
|---|---|---|
| `CustomFieldDefinition.Id` | UUID v5 of `<Class>/<Type>/<Name in NFC>` in namespace `01103c21-34e1-43c8-a8d4-11285c06f23a` | the type is in the id as the FwData file spells it, so that spelling is permanent; a field remade with another type is another field |
| `ReviewMark.Id` | first 16 bytes of SHA-256 of `reviewed/<entry id>` | not a UUID with a version; the same recipe as `LookupKey` |
| `ViewAssignment.EveryoneId` | constant `7a82333b-75cd-41cc-ace5-1a9652551cb8` | |
| `CommitHelpers.FieldWorksClientId` | constant `4727b351-ef31-429d-9ab0-21a58faa8ea1`, the client id of every FwHeadless merge in every project | apps look for it |
| `VariantTypeRef.UnspecifiedId` | FieldWorks' own id `3942addb-99fd-43e9-ab7d-99025ceb0d4e` | |
| View field of a custom field | `custom-<definition id>` in `ViewField.FieldId` and in the three read-only lists | made and read only in the viewer (`lib/views/custom-fields.ts`); the backend stores any string |
| Homograph lookup keys | `HomographGroup.LookupKeys` | other keys need a major model version |

## 4. Commit metadata

| Key | Example | Written by | Read by |
|---|---|---|---|
| `ExtraMetadata.RestoredEntry` | `"<entry id>"` | restoring a deleted entry | history and activity only |
| `ExtraMetadata.RestoredVersion` | `"<commit id>"` | restoring an older version | history only |
| `ExtraMetadata.UndoneChange` | `"<commit id>"` | undoing one change | history only |
| `ExtraMetadata.LexemeFormEdit` | `"{\"Seen\":\"<commit id>\",\"Shown\":{\"<entry id>\":{\"LexemeForm\":{\"en\":\"a\"},\"MorphType\":\"Stem\"}}}"` (JSON in a string) | every commit that patches a lexeme form or morph type | **the FieldWorks merge**, to tell which form was meant. The reader skips a note it can't read and ignores the morph type |
| `AuthorName` = `FieldWorks`, client id above | | FwHeadless | apps, `SentToFieldWorks` |
| `ChangeEntity.AuthoredModelVersion` | `8` | Harmony | apply rules: links and homograph numbers behave as before when it is below 4 |

No apply rule reads the three restore keys, so they can change later without a model version.

## 5. Model versions

| Version | Name | Lists |
|---|---|---|
| 3 major | Rebuild | nothing: repairs projects |
| 4 major | Keep copied data in sync | 8 existing types from version 0 on; variants; merges; 5 existing types whose target follows merges |
| 5 | Custom fields | 6 types |
| 6 | Reversal entries | 7 types |
| 7 | Reviewed mark | `SetReviewMarkChange` |
| 8 | Subsenses | `SetParentChange:Sense` |
| 9 (lane 3) | View assignments | `SetViewAssignmentChange` |
| 10 (lane 3) | Read-only fields in views | `CreateCustomViewChange`, `EditCustomViewChange` |

Harmony registers a change type only by listing it, so a type that isn't listed can't be written at all.
`DataModelSnapshotTests.VerifyModelVersions` pins the list, `ConfigRegistrationTests.AllChangesAreRegistered` finds a class that was forgotten.

## 6. Migrations

Device database (`LcmCrdt/Migrations`), all additive except the first:
`ProjectedForeignKeysNoAction` (rebuilds tables: cascades become no action), `AddExamplesToEntrySearchTable`, `AddVariants`,
`AddCustomFields`, `AddReversalEntries` (with triggers), `ComponentSenseWithoutForeignKey`, `IndexSnapshotLookups`, `AddReviewMark`,
`AddCustomFieldTargets`, `AddParentSenseId`, `AddCustomFieldsToEntrySearchTable`, and on lane 3 `AddViewAssignment`.
Projected tables and the search table can be rebuilt from snapshots, so none of these holds data that exists nowhere else.

Server database (`LexData/Migrations`): `AddCrdtCommitsSyncIndex` (an index), `AddProjectLinks` (tables `ProjectLinks`, `ProjectLinkUses`,
`RemovedProjectMembers`). `ProjectLinkUseStatus` is stored as a number with fixed values (0 to 4); `ProjectLink.Role` like every other role.
Server tables can be migrated in one place, so they are the least permanent thing here.

Enums inside changes are all text. `FixedListsInChangesTests` pins their values.

## 7. Files beside a project on the server

| File | Example | Lives | If an older or newer server reads it |
|---|---|---|---|
| `<project>_snapshot.json` (changed) | adds per entry `VariantOf`, `Variants`, `CustomFields`; per sense `CustomFields`, `ParentSenseId`; at the top `VariantTypes`, `CustomFieldDefinitions`, `ReversalEntries`, `LexemeForms` | from one merge to the next | a missing `CustomFieldDefinitions`, `ReversalEntries` or `LexemeForms` is null and means not known; a missing `VariantTypes` or `Variants` is empty, which is true of every snapshot from before variants |
| `pending_merge/state.json` | `{"Id":"1a2b3c4d","StartedAt":"…","FwDataWriteTimeBeforeSave":"…","Sent":false,"BaseSnapshotHash":"…","BaseSnapshotWriteTime":"…","FwDataHashBeforeSave":"…","FwDataWasReplaced":false,"CommitMessage":"FieldWorks Lite sync 1a2b3c4d"}` | while a merge is unfinished | members added later are nullable or false, and null is read as "recorded by an older version" |
| `pending_merge/snapshot.json`, `fork.sqlite`, `sent_to_fieldworks.json` | as the project's own | the same | the same |
| `<project>_sent_to_fieldworks.json` | `{"Commits":{…sync state per client…}}` | from one merge to the next | unreadable or missing means "not recorded", and the merge falls back to dates |
| hg commit message | `FieldWorks Lite sync 1a2b3c4d` | **for good**, in the project's Mercurial history | a later sync finds its own merge by it |

None has a format number. That is fine as long as each new member keeps reading as "not known" when missing, which all do today.

## 8. API between apps, plugins and FwHeadless

`Entry.Variants`, `Entry.VariantOf`, `CustomFields` on entry, sense and example, `Sense.ParentSenseId`, and the new calls for
variant types, custom field definitions, reversal entries, review marks and merges. Rules that are already in the code and that every
later member has to follow: a missing `CustomFields` means unchanged, never empty; `Merged`, `FromMerged`, `MergedHere`, `Variant.Id`
and `Order` are internal and not sent.

## Questions asked of each

### Redundant, stored twice, or named differently

| # | Finding | Rank |
|---|---|---|
| R1 | **Two parents, two shapes.** `SetParentChange:ReversalEntry` has `ParentId`, was named "so that this can become a generic class when other objects get parents", and the next feature then added `SetSenseParentChange` with `ParentSenseId`. They also differ in rules: the first refuses loops, the second stores what it is given. | worth changing: rename `SetSenseParentChange` to `SetParentChange:Sense` (the property can stay), or drop the comment's promise. A rename costs one class name, two verified files and the saved sena-3 project |
| R2 | **Type names come in four styles**: `CreateXChange`, `Merge:Entry` and `SetCustomFieldText:Entry` (no "Change"), `SetOrderChange:ReversalEntry` (with), `delete:` and `jsonPatch:` (lower case). The new names added the second style. | leave. Nothing reads meaning from a name, and the old styles can't be changed anyway |
| R3 | **A custom field is named in two ways**: its id as a key in `CustomFields.Texts` and in `SetCustomFieldText`, and `custom-<id>` in views. The prefix is needed, because views keep built-in names in the same list. But the format exists only in TypeScript. | worth changing, no format change: one constant and one check on the backend, so that a second client can't write another spelling |
| R4 | **`ReviewMark` stores its entry twice** (`Id` is a hash of `EntryId`) and copies author and time from the commit it also names. | leave. The hash can't be turned back, and queries join on `EntryId`, so a mark with another id still counts |
| R5 | **Variant types are ids, complex form types and publications on an entry are copies.** The newer one is the better one. | leave |
| R6 | **Three metadata keys for three kinds of restore**, each holding one id. | leave: display only |
| R7 | **Two recipes for ids made from data**: UUID v5 for field definitions, cut SHA-256 for review marks and lookup keys. A review mark's id and a lookup key share one space in `References`; they can only meet if somebody makes a lookup key that starts with `reviewed/`. | worth changing if cheap: make review marks v5 too, or write "no lookup key may start with `reviewed/`" beside `LookupKey`. After release only the sentence is possible |

### Missing, and impossible to add later

Nothing that can't be added by a new nullable member and a model version. Looked for and found present: who and when (commit), what the
author of a merge, undo or delete knew (`Included`, `IntoId`), which FieldWorks state a lexeme form edit was based on (`LexemeFormEdit.Seen`),
which changes a reviewer had (`Seen`).

Not stored, and judged not needed now:

- A custom field text change doesn't say which FieldWorks state it was based on. It doesn't need to: it sets one writing system of one field, and the field's id says which definition was meant.
- A reversal entry doesn't name its index, only the writing system. The earlier study accepted that while FW Lite creates no reversal entries; that still holds on this branch (links are added from FW Lite, entries are not).
- A list field's list is there now (`ListId`), which that study asked for.
- `SetViewAssignmentChange` has no role or lock. Its own comment says how to add them.

### Defaults and nulls

`StoredFormatAuditTests.WhatAMissingMemberCountsAs` (new, a verified file) lists for every change type what each member is when it is missing.
Apart from `$type` and a patch's document, **no member is needed**: everything else reads as null, zero, false, `default` or the empty id.
That is how System.Text.Json reads and it is true of the released types too, so it is a fact to know, not a fault of this work.
Where the missing value has a meaning of its own:

| Member | Missing reads as | So |
|---|---|---|
| `SetReviewMarkChange.Seen` | nothing was seen: the word needs another check | done, was D1 |
| `SetParentChange:Sense.ParentId`, `SetParentChange:ReversalEntry.ParentId` | null: top level | inherent, leave |
| `EditCustomFieldDefinitionChange.*` | unchanged, and still missing when it is sent on | done, was D2 |
| `SetCustomFieldText.Text` | null: clear | inherent, leave |
| `SetCustomFieldText.Ws`, `CreateReversalEntryChange.WritingSystem` | `default` | harmless: no such writing system |
| `AddVariantChange.MainEntryId` and other ids | the empty id | the link is created deleted, because that entry doesn't exist |
| `DeleteWithMerged.Included` | null | read as "knew of no merge" (`MergeReactions`), which undoes them: the safe side |
| `ReadOnly*Fields` (lane 3) | null: unchanged | right |

- **D1, worth changing.** In `SetReviewMarkChange` a null `Seen` is a command. If a later version ever writes what the reviewer saw in another member (a shorter form, for a word with a long history), every app that knows the type but not the member reads a mark as "take it away" and shows that until its update. A separate `RemoveReviewMarkChange`, or an explicit `"Marked":false`, costs a few lines now. It heals after the update either way, so this isn't a must.
- **D2, leave, write the rule down.** `EditCustomFieldDefinitionChange` sets all six members, so a member added to it later is reset by every edit from an app that doesn't know it. Only the sync writes this change, and one server writes it per project, so there is no second author to lose against. The rule, already written for views on lane 3, belongs here too: a later member of a definition gets its own nullable member that means "unchanged" when missing, and a model version that lists the type again.

### Names and types that could hurt

- **N1, leave.** `ViewAssignment.ViewId` is a string that holds either a view's id or the name of a `ViewBase` value. The two names (`FwLite`, `FieldWorks`) are now permanent in two places: `CustomView.Base` and here. Nothing breaks unless the enum is renamed.
- **N2, leave.** `WsSelector` is FieldWorks' magic number and `Type` its file spelling. Open on purpose, so that a value FW Lite doesn't know passes through.
- **N3, worth knowing.** `Seen` in a review mark is a list of commit ids: about 40 bytes per commit that ever touched the word, in the change and again in each snapshot of the mark. For ordinary words that is a few hundred bytes. A word edited a thousand times costs 40 kB per mark. Not measured on a real project here. If it turns out to matter, D1 is what makes a shorter form possible later.
- **N4, leave.** `LexemeFormEdit` is JSON inside a string inside metadata, and each such commit carries the whole forms it showed. It is the only metadata that a merge depends on. Its comment already says a new format needs a new key.

### Stored but could be worked out

Headwords on links, author and time on a review mark, `MergedHere` and `FromMerged`: all in snapshots only, all rebuilt by replay. Nothing derived is stored in a change, with one exception that is deliberate: `MainEntryId` beside `MainSenseId` in `AddVariantChange`, as the fallback when the sense isn't there.

## Tests

Already there before this audit, and checked to cover the new types:

- round trip through the real options, for every registered type, also as `IChange` with the sync options: `ChangeSerializationTests.CanRoundTripChanges`, `...AsIChangeWithSyncOptions`
- kept by an app that doesn't know it, read after its update, sent on: `CanReadAChangeThatWasStoredByAnAppThatDidNotKnowIt`
- as the server returns it, properties sorted, also inside a merge's `Edits`: `CanReadAChangeAsTheServerReturnsIt`
- stored form pinned: `ChangeDeserializationRegressionData.latest`, `SnapshotDeserializationRegressionData.latest`, `DataModelSnapshotTests` (four files), the saved sena-3 project
- an older app opens the database and has everything after its update: `ModelVersionUpgradeTests` (links, variants, every merge change), `CustomFieldUpgradeTests`, `ReversalEntryUpgradeTests`, `UnreadableChangeSyncTests` (over HTTP and over a folder)

Added on this branch, all green:

| Test | Shows |
|---|---|
| `StoredFormatAuditTests.AMemberThatALaterAppAdded_IsKeptAndSentOn` (every change type, 98 cases) | a member that a later app adds on a change is read past, the change still equals what this version knows, and the member is written again unchanged with both sets of options |
| `StoredFormatAuditTests.WhatAMissingMemberCountsAs` (verified file) | for every type and member: needed, or what it is when missing. A member that becomes needed, or a default that changes, now shows up as a diff |
| `ReviewMarkAndSenseParentUpgradeTests.ChangesStoredByAnAppOneVersionOlder_AreAppliedAfterTheUpgrade` (versions 6 and 7) | the two newest types had no test of an older app. It stores them unread, edits the same sense, and after the update its snapshots equal those of a device that always knew them, and a full replay |

Not run here: the same older-app test for versions 9 and 10 (lane 3 has its own tests, `DefaultViewTests` and `ReadOnlyViewFieldsTests`, which were not run in this audit); the server-file formats, which only FwHeadless tests cover; anything with a real FieldWorks or a real device.
When lane 3 is merged, `WhatAMissingMemberCountsAs` will fail until its verified file is accepted with the new members: that is the test doing its job.

## The seven assumptions about the other design

From `02-reconstruction-assumptions.md` of the stored formats study. Only where they bear on what is stored here.

| # | Assumption | Matters for these formats? |
|---|---|---|
| A1 | the other design changes a custom field by property name, whole value | **Yes, but it can't hurt this format.** If wrong, the two designs tie on concurrent edits. `SetCustomFieldText` per field and writing system is the finer grain either way, and a coarser change can be added beside it later; the reverse would not be possible |
| A2 | a closed list of value types without a fallback | No. This format's types are open strings, and the rule "a new kind gets its own map and change type" doesn't depend on it |
| A3 | an entry reference is one object, loops found only on open | Only for a later decision: whether to add the whole reference beside the links. Links for variants are added here by a type of their own, so a reference object can still be added without converting them |
| A4 | a readable key of name, id and type | No. The key here is the definition's id; a reader without definitions is the only case for the other key, and none exists |
| A5 | the other design keeps grouping, order, "show under" and "listed in" | **Yes, as a known gap, not a fault**: these are not in `Variant` or `ComplexFormComponent`. They can be added as nullable members or a record beside the links. Nothing stored now would have to change |
| A6 | the reversal index is an entity there | No, while FW Lite creates no reversal entries. An index record with an id computed from the writing system can be added later, the way field definitions are |
| A7 | nobody edits these three in FW Lite there | No |

None of the seven, if wrong, makes a format on this branch something that has to be converted.

## Ranking

**Must change before release:** nothing.

**Worth changing** (each is cheap only before the release that contains its model version):

1. D1: a mark that is taken away should say so, not be a missing list.
2. R1: one name for "set the parent".
3. R7: one recipe for ids made from data, or the sentence about `reviewed/`.
4. R3: the `custom-` key as a backend constant with a check.
5. D2: the "a later member means unchanged when missing" rule, written beside `EditCustomFieldDefinitionChange`.
6. Decide the release order of versions 5 to 10 before the first of them ships: a release can't leave out a lower version.

**Leave:** R2, R4, R5, R6, N1, N2, N4, the server files without a format number.
