# Independent review of PR 314 (custom-field-targets)

## My own list, written from the production diff only (before tests, PR text, author notes)
1. Edit from a writer without the two properties: JSON gives null, which means "no list". Erased. Does next FwHeadless sync see CRDT != FieldWorks and send again once?
2. Old and new FwHeadless in turns: fight for ever? Old one can't see the difference (its model lacks it), so it must not send anything.
3. First upgrade: stored definitions have null, FieldWorks has values. Snapshot file (JSON) without the properties vs CRDT with. Exactly one edit per list field, second sync none.
4. Field remade as another type/class: new id. As another list, same type: same id, edit. Values edited concurrently on another device.
5. A create on an existing or deleted field: create does nothing on a live one / restores a deleted one, so must carry both properties.
6. Name NFC/NFD: id same, Name differs. Must not send edits every time; must still send when something else differs; and the "FW Lite has the same fields" check must agree.
7. Destination class 0 / unknown class name; list root Guid.Empty; liblcm throwing for text fields.
8. JSON names of both changes; constructor parameter names must match properties or value is silently lost.
9. Replay from start equals incremental; EF column and linq2db mapping both exist; snapshot JSON of older DB.
10. Deleted custom list: root guid dangling -> must not throw nor be a reference that deletes the field.
11. Import into a new project, first sync of an existing project.
12. TS types, activity/diff view shows raw new fields?
13. Later types: sequence, atomic, StText, MoForm, GenDate...

## Planted bugs (seven, existing tests; log /tmp/run/cftr-plant.log)
- edit loses ListId: noticed in 3 LcmCrdt tests + 1 sync. Empty guid stored as a list: 2 bridge tests. Other JSON name in create: 2 pinned JSON. Null means "keep the old one": 1 LcmCrdt.
- accent fix undone: AFieldRemadeWithItsNameSpelledInOtherCharacters_IsNotUpdatedForever fails, as it should.
- NOT noticed: a different spelling of the name hides every other change (stale list for ever); the sync ignores another destination class alone. Tests added.

## Race "writing system 'en' already exists"
- CI trace: LcmCache.CreateNewLangProj > WritingSystemManager.Save > LdmlInFolder..Save > LocalWritingSystemRepositoryBase.OnChangeNotifySharedStore > GlobalWritingSystemRepository.Set > WritingSystemRepositoryBase.Set throws.
- Decompiled SIL.WritingSystems 18: OnChangeNotifySharedStore calls TryGet, CanSet and Set, each taking the mutex by itself. Two projects saving the same new code at once: both see it missing, the second Set throws.
- Reproduced with a throwaway program (4 threads, 150 rounds, own folders + one shared store): 4 failures with this message; 0 with one lock around the save.
- Same store and same root (steps on the shared store that aren't held together) as "key 'fr' not present", but another window: there it is between our add and our save (UpdateDefinitions, _lastFileStats). A fix that only guards UpdateDefinitions doesn't cover this one. Creating a project (CreateNewLangProj saves) must be under the same lock as load and save.
- Not caused by PR 314; it only makes real projects in tests, which raises the odds.
- Both unnoticed bugs planted again: AFieldRemadeWithItsNameSpelledInOtherCharactersAndAnotherList_GetsItsNewList and WhatAnOlderServerCleared_ComesBackOnce(destination only) fail.

## Judgement of the format
- liblcm 11.0.0-beta0184 decompiled: metadata holds class, type, name, label, help, ws, destination class, list root (+ xml, signature, source, flid). XMLBackendProvider writes name, class, type, destclass (a NUMBER), wsSelector, helpString, listRoot, label. All eight are stored; nothing is missing. UpdateCustomField can change only label, help and ws, so a changed list or class always means a remade field.
- Enough for numbers, dates, GenDate, RA/RC/RS lists, StText, allomorph fields (class name is free text). Names good. null DestinationClass = not an object, or any class, or not known yet (test builds): told apart by Type, and healed by the next sync.
- ValuesAreSynced: an older server that doesn't sync a type yet would set it back to false once per change of server. That is right while it runs, because it doesn't keep those values up to date. Reasoned, not run.
- ListId isn't a Harmony reference: right, the list isn't stored and may be gone.
- Two fields with one id (accents): import and sync throw ArgumentException "same key" before any word changes. Loud, unclear message. Test added.
- Risk for later: a new definition property needs a model version that lists both changes. Was missing in ADR 0003, added as rule 6.

## ADRs
- Every named test exists on the branch it is said to be on; numbers match lab-notes 01 and 03. All three say the other code was not read and mark provisional parts; no names. Fixed in 0003: destination class is a number in the file; ValidTexts missing in the list of places; the two-fields weakness; rule 6.

## Runs
- 0c215f79d: Fork API 52620835740 and Fork FwLite 52619474437 green.
- 0cd79fd17: local custom field tests MiniLcm 84, LcmCrdt 73, sync 48 (bridge 24 at 0c215f79d code); Devin clean; Fork API 52624885170, Fork FwLite 52624888527.
- Fork API (52624885170) green, Fork FwLite (52624888527) completed failure when this was written.
- Fork FwLite 52624888527 (0cd79fd17) is RED: only FwDataFactorySaveTests.CloseProject_DoesNotThrowWhenTheFileCantBeWritten, same message, same OnChangeNotifySharedStore > Set, but reached through LcmCache.Dispose > WritingSystemManager.Save (inside CreateNewLangProj). So Dispose must be under the lock too. 2 of 3 Fork FwLite runs on this branch hit the race. Not rerun.
