# Independent read of #342 (52085d519)

## Risk list, written before tests and description
R1 An id merely not loaded: identity map must hold surrogates of everything -> HasObject true. Test: valid id straight from file must survive and be merged.
R2 Id exists but isn't a list item: must stay.
R3 Merge refused afterwards: only the dead id may be gone, object not dirty, and valid values must be there after the rollback. Undo of the unit of work doesn't know of the removal.
R4 Multi-value list fields (collection/sequence): do they hold dead ids at all, and does MergeObject throw?
R5 Merged owned objects: lexeme form, allomorphs (repeated), grammatical info, pictures, examples. Which does MergeObject merge recursively, and does each go through MoveCustomFields?
R6 Built-in reference fields with a dead id (liblcm cleans those itself on delete; only corrupt files).
R7 Key identity Tuple<ICmObject,int>: field ids of superclass; subclasses of MoForm.
R8 Target has dead id, source a valid one: the valid one must win (that is the point of the drop on both).
R9 Item deleted in the same session (value may be a dead ICmObject, not an id), and in the file before.
R10 Lite's undo after such a merge, second sync, sync killed between.
R11 Nothing left over: no write, no new modified date (dictionary removal isn't registered, so never dirty by itself).
R12 The same leftover on a THIRD object: does it break other steps of the sync (deleting a list item in FieldWorks reads the field on all objects)?
R13 Count of refused merges.

## First run (own test: real project file, saved and opened again before and after the item is deleted)
- FOUND, not from #342: liblcm also leaves the id in custom fields of type ReferenceSequence when the item isn't the last of several
  (EnsureCompleteIncomingRefsFrom calls LastOrDefault, which for IList<ICmObject> loads only the last one). MergeObject then throws, merge is refused.

## Results
- Planted bugs in ForgetDeletedItems (9; each run against the author's 36 cases and my 9 on disk): only one side (1,3), not for forms (2), not for senses (9), only the class's own fields (4), dead object ignored (5), every read item dropped (6), every unread item dropped (7), dead id ignored (8). The author's tests catch all nine; mine all but 5 and 6, which can't happen after reopening.
- R1/R2 safe: IsValidObjectId looks in liblcm's map of all objects of the file, loaded or not, and says no only for a bare id. The kind of object isn't looked at. A valid item stays (file compared).
- R3/R11 safe: removal isn't registered, so it never marks an object as changed. After a merge refused for another reason, saved file is identical to before for every object.
- R4 collections: liblcm cleans them on delete (tested on disk). Ordered custom fields (ReferenceSequence): id can stay and the merge is refused, as before #342. As far as I know FLEx can't create such a field (from memory). Not fixed.
- R5: lexeme form, repeated allomorph and sense covered. Pictures and examples move, aren't merged. Grammatical info can't have custom fields in FLEx (from memory); liblcm merges equal ones without going through MoveCustomFields.
- R6: components of a complex form (built-in ordered field) are cleaned by liblcm, also after reopening.
- R10: undo in Lite after such a merge gives both words back (new test). Drop and merge are in memory in one unit of work and saved once at the end, so nothing between them can reach the file (by reading, no kill test).
- R12: a leftover on another word doesn't stop deleting another item or a part of speech. liblcm swallows the error, stops looking, and so can leave more ids.

## Refused merges (open point)
- User sees today, both in FW Lite's sync dialog and on the lexbox project page: success, "N changes applied to FieldWorks", N included every refused merge (twice when the entry and a sense were refused). Next sync: "1 change applied to FW Lite", and the word is back. Only the log names the refusal.
- Fixed in 895e9e6a3: refused merges aren't counted (tests ARefusedMerge_IsNotCountedAsAChange, both failed before: 2 instead of 1, 2 instead of 0).
- Trap: FwHeadless skips the closing Send/Receive at 0. A sense created for a merge that is then refused wasn't counted, and would have stayed unsent. Now counted; WhatIsCreatedForARefusedMerge_IsCounted failed first.
- Dry run ("preview") still counts it: it can't know without trying. No screen or endpoint uses the dry run, only the debugger, command line and tests.
- Proposed, not built (screens and SyncResult): RefusedMerges number in SyncResult, and one sentence in both frontends, like "1 merge couldn't be made in FieldWorks. The word will come back."

## Run
- Sync tests with "Merge" in the name: 352 passed at 895e9e6a3 (local). Bridge tests not run: their code is unchanged since 52085d519.
- Not run: FieldWorks, Send/Receive, FwHeadless tests, combined branch with the two new commits.
- CI 52681049705 on 895e9e6a3 (pending at 04:43 UTC). 52674595806 was already running, so not cancelled.
- Worktree /home/user/wt/rev342 (local branch review-342).
