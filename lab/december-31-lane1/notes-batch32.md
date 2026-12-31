# notes-batch32 (start 07:55 UTC, Dec 31). Worktree /home/user/wt/batch32. Logs /tmp/run/b32/
## Pairs that meet for the first time (written before merging)
P1 edit lock (#408-410) x conditional save (#399 onlyIfStill, open word): compare + save in one lock; refusal releases it; second save can't deadlock
P2 edit lock x new FieldWorks edits of lane 2 (#308 order of subsenses, #406 restore, #309 pictures): any that begins an edit without the lock?
P3 edit lock x new reads of lane 2 (lazy lists read during an edit)
P4 #406 restore search x reader31 3e5ffe20c (IsMerge) x c62bd8bdb/349eb33e8 (late links to a restored meaning)
P5 judge: order of siblings (lane 3) x both moves (reader31)
P6 #308 "sync compares only senses with the same parent" x both judges' expected orders
P7 open-word: messages/notes x lane 2's message with "Restore" after a deletion (#406), merge message (#273) - one rule for messages
P8 open-word replaced texts x #403 recording dialog shows texts read only
P9 #309/#352 pictures and recordings not arrived x replaced recording named "Recording"
P10 updateEntryOverNewer x restored meaning (own save after restore; deleted part) 
P11 web API saves before answering (#409) x local API, notify wrapper, TriggerSyncAfterWrite
P12 #404/#405/#413/#414 activity names x new change types/labels; order of model versions; generated types; texts
P13 save on dispose switched off for web API x MiniLcmJsInvokable.Save for FwData
P14 history in the project's writing system order (combined a3fbb561c) x conflict view
## Merge 1 (lane 3), judge of the order (P5)
Accepted now = siblings right (lane 3), AND in the two "neither saw the other" timings exactly both moves among siblings (reader31), AND, when a subsense isn't directly behind its parent, also right by reader31's rule for the whole list.
Stricter than lane 3: the two timings; subsense away from its parent (lane 3 alone accepted S1a before S0 while its parent is S1: new test).
Accepts what reader31's refused only in one case: the subsenses are with their parents and each group of siblings is right. That refusal was wrong: FieldWorks stores the order inside the parent, two FieldWorks users get exactly that from Chorus (lane 3's cases, compared with OnlyFlexXFirst/Second), and the whole list mixes both people's changes only because FwLite shows it flat.
All cases of both test files kept, 5 new. 22 pass.
## Merges 2 to 4
- lane 2 (reader's branch): no conflict, but RestoreLatePartsTests used GetEntryIdsWithLostParts, renamed to GetIdsWithLostParts by #406: didn't compile. 
- open word: conflict in FwDataMiniLcmApi.UpdateEntry (compare before the edit vs inside it) -> inside, with the new argument; imports of EntryView. ca354bc49 brought the compare back outside: again put inside, with SingleTexts (reads field definitions, synchronous).
- newest lane 3: conflict in MiniLcmRoutes.UpdateEntry (404 when deleted meanwhile) -> theirs with onlyIfStill: null.
- heads of #373-#375, #365, #390, #400, #186, #354: only #399 again, no line changed here.
- Lines that one side lost (lost.py for all merges): only lines with a newer form.
## Pairs
P1 test OfSeveralWindowsThatSaveTheSameText (4 windows, 100 saves), WhatWasEditedWhileAnotherEditWaited (onlyIfStill). Second save: a new edit after the first was rolled back and its lock released (finally); the app's save queue sends one after the other.
P2 lane 2 changes nothing in FwDataMiniLcmBridge; grep: no edit outside ActionHandlerHelpers except NewProject.
P3 same; reads inside the edit (GetEntry, GetSense, definitions) re-enter the lock on the same thread.
P4 all restore tests + new ALateLinkToARestoredMeaning (4) + private fuzz (86 random histories with RestorePart, merges, links, variants: search compared with a full look, 0 missed)
P5 see merge 1; survey of 13 pairs of orders in all 12 timings: no finding
P6 SenseParentSync, Tree tests, survey
P7 test in restore-meaning.test.ts, 1280 and 390 px
P8 #403 only styles read-only texts; its test and changed-elsewhere pass together
P9 lane 2's media tests; the message names a replaced recording by its uri, doesn't read the file: no contact
P10 P7 + RestorePart doesn't touch contents (read), PartRestoreTests
P11 LocalApiSaveOrder, DeletedMeanwhile tests
P12 vitest, svelte-check, i18n extract without changes, generated types unchanged after the build, EF: no pending changes; versions end at 10
P13 LocalApiSaveOrderTests; windows save through MiniLcmJsInvokable as before
P14 vitest change-summary, restore-version UI tests
## State 09:20 UTC
Final fc22d76ea, pushed. CI by hand: FwLite 52938265249, API 52938268142, UI 52938270786, everything 52938272761. b32-section/rows/changed written; dry run of desc.py: nothing missing, 17 new rows: `desc.py 32 31 901072ea1 <final> <ci file>` (needs cur.md = body of #149). #149 not touched. Worktree left in place.
Plant: compare moved out of the edit -> OfSeveralWindows... fails, WhatWasEditedWhile... with onlyIfStill doesn't (it waits after the... compare), so only the new test guards it.
