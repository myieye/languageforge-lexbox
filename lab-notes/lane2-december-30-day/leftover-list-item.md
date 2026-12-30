# Leftover id of a deleted list item

Draft #342, claude/merge-with-deleted-list-item, 52085d519, on claude/merge-dynamic (#288, e193f969e). CI run 52674595806 started by hand, not waited for.

1. **Reproduced** on plain lab-batch23-b (0be9e8a7f) with the real sync. Lane 1 hadn't changed MoveCustomFields on any branch (checked 03:28 UTC).
2. **Real projects get there** (liblcm on files on disk, 9 cases each for a field on a sense and on an entry):
   - Delete, DomainDataByFlid.DeleteObj and merging the item into another one all leave the id, for project lists and built-in ones, and through save, close and reopen.
   - Exception: a field on an entry, item deleted in the session in which the field was set or read. LexEntry clears that one.
   - Loading repairs nothing. FixFwData does ("Removing dangling link"). By its own docs in our repo FLEx Bridge runs it only after a merge.
   - Undoing the delete brings the item back, and the id is right again. So don't clean it up earlier.
   - That FieldWorks deletes items with DeleteObj is from memory, not checked.
3. **Cases** (102 in the full matrix on batch 23-b, field with id gone / none / good on either side):
   - Sense and form: all 40 refused. Entry: 10 refused of 20 (as loaded from a file), 10 fine. Example: 20 fine.
   - Deleted before or after the merge: no difference.
   - Refused: A, or A(a1), stays in FieldWorks with its values; good items stay on it. Nothing seen lost, but the user's merge is undone.
   - Report: not honest. SyncResult counts the refused merge as a change; only the log has the error.
   - Editing, moving and deleting word, sense, example: fine. Morph type of the form: differs between the sides also without the leftover, so not part of this.
4. **Fix:** ForgetDeletedItems at the start of MoveCustomFields, for both objects. Every MergeObject of words, senses and forms goes through there. No stored types.
   - It changes liblcm's dictionary directly, so liblcm doesn't know: if nothing else marks the object as changed, the file keeps the id. Harmless, as before.
   - Tests: 36 new, 30 fail without the fix. 322 merge tests of the sync and 119 MergeEntriesTests pass; with the fix on batch 23-b, 300 (custom fields, recordings, these).

Not covered: fields with several items and an id without an item. liblcm clears those itself on a delete; only a joined file could have one, and FixFwData runs then.
Not run: FieldWorks, Send/Receive. Read by nobody but the author.
Open for lane 1: should a refused merge be told to the user, or at least not counted as done?
