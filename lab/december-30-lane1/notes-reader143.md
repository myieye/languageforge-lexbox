# reader143: started Dec 30 05:45 UTC

## My own list for A (restore a deleted word), before the tests or the description's risk table were read closely

1. FieldWorks adds a meaning/example while the word is deleted in Lite; after restore wrong place, FW reordered, second sync not empty.
2. FW moves (reorders) meanings meanwhile: Lite can't follow a deleted parent, restore pushes the old order into FW.
3. FW deletes a meaning meanwhile: does the restore bring it back in FW?
4. FW edits a gloss meanwhile: does the restore overwrite it with the old text?
5. Deletion synced -> FW word gone, restore must create again: same ids, order, links, link order, examples.
6. Second device adds a meaning/example/link offline before it hears of the delete; arrives before/after the restore. Orders equal to existing positions.
7. Second device deletes a meaning, moves one to another word, moves one into this word, offline.
8. Links: both directions, to a meaning; other end deleted; other end's meaning moved; link order among components.
9. Two devices restore: same ids; commit order -> same state? delete after restore?
10. Snapshot regeneration equals incremental.
11. The deleted word visible to queries while children are created under it: the fix picks a position by looking at deleted siblings; does it count siblings deleted before the word was deleted? positions between two equal ones?
12. FW moves a meaning of the deleted word to another word, or from another into it.
13. Sync with a crash between: snapshot file out of date.
14. Order pick reads the live DB; a sync that writes many: slow for big words?

## My own list for B (lost access notice), before tests and description's details

1. 401/403/404/500/502/HTML 200 from a proxy during the check -> "no access" wrongly. 2. Project list from a cache (LexboxProjectService caches lists). 3. Expired login: token refresh fails, or interactive only. 4. Viewer: refused upload vs refused download. 5. Org access; confidential project; site admin (list holds only own projects? then "not in the list" is wrong for an admin). 6. Another server than the one of the login. 7. First upload (project not yet in list). 8. Project list keyed by id or by code (same code, other id). 9. Retry repeats forever, or each 5 min timer renews the login and hammers the server. 10. Notice stays after success; after switching user; after another project. 11. Unsent count: includes all commits or changes? 12. Two syncs at once; the lock while the retry runs. 13. Offline during the check. 14. A deleted project; restored project. 15. The background sync after sign-in. 16. Text: wrong for viewers "all your changes"; plural; long names; phone. 17. aria-live, icon name, focus after the dialog closes. 18. Old server version. 19. Sync stops for good (state blocks the sync triggers)? 20. No-server projects.

## A, first results on #143 at 2ebe13ef2 (05:45-06:15)

Table: temporary test ZzRestoreTableTests (worktree r143f, not committed): one FieldWorks project, three CRDT copies plus the one that syncs with FieldWorks, one word family per case, compared with a run in which nobody deletes.

- FAULT 1 (fixed): what FieldWorks reorders while the word is deleted (meanings, examples, components, also the word's place in another complex form) went back to the old order in FieldWorks; a component added meanwhile came at a random place. 17 of 90 cases, now 6 of 98; the 6 are removed links, a documented limit (can't be told from a word deleted in FieldWorks).
- Sync blocked (Single() in FwData CreateComplexFormComponent) when restore happens before the device has the sync's result: being looked at.

## A, done (3be61dc2c on #143)

- Pushed 3be61dc2c: order of meanings, examples, pictures and components that FieldWorks changes or adds while the word is deleted. 3 of 5 new tests failed before it.
- Restored by a device without the sync's result: what was added meanwhile stays deleted (known limit), also a meaning that was moved INTO the deleted word: it is then in neither word.
- On #143 alone (not on batch 24) such a restore can block the FieldWorks sync when the linked meaning was moved in FieldWorks: fixed with a test in the next commit.
- Trial merge of 3be61dc2c into the local batch 25 (3b493d554): worktree r24b, conflicts in 4 files, script /tmp/run/r143/resolve.py. Extended table there (variants, subsenses, merges).

## B: tests made stricter (upload refusal starts no check; role right after being added again; web page as list; unsent count follows; screen reader status)

- 4474dddec on #143. Tables: /tmp/run/r143-table-fix-_.txt (593 cases + 8 blocked, afterSync-both stopped by a loop of two people's links, which also happens without a restore) and /tmp/run/r24-table-fix-_.txt (680 cases, 0 blocked, 0 differing). Test source: /tmp/run/r143/table-143.cs and table-batch.cs.
- Resolved trial merge into batch 25: /tmp/run/r143/trial-merge-b25.patch (without 4474dddec, whose line batch 24 already has).
- Batch, small: a subsense that FieldWorks adds meanwhile, or whose parent another device moves meanwhile, comes back as an ordinary meaning in FieldWorks. Reversal links were not in the table.
- Planted: 13 in A, 3 unnoticed (1 tested since); 10 in B.
- Pushed: claude/lost-access-notice 41e7a9e1b, claude/lab-lost-access-on-everything 09c6bd833.
