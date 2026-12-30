# reader23
Worktree /home/user/wt/reader23, branch claude/lab-reader23. Scratch /tmp/run/r23.
## Own list of suspects (before the author's notes)
1 sense numbers by index left in joins (outlines, gloss order, add words, merge dialog, comments)
2 stale marks in masses besides parents: homographs, field definitions, reversal links
3 fw tree flattened by orders after merge / undo
4 merge/undo with parents; loops in FollowMerges and ChangedAgainHere
5 upgrade: develop, Dec 1 release, batch 22; snapshot without targets
6 older app gets SetSenseParentChange as unknown: blocks merges only if FwHeadless is older; review mark's Seen
## Done
- 7948ec51d: a file deleted on both devices stopped all word events of that sync (InvalidCast in ChangedAgainHere, from #320). Red first.
- RandomTreeSyncTests (not committed yet): 2 devices + server + FieldWorks. 120 histories: only one text lost to a concurrent Lite merge, which is the decided rule (later text wins), so the test doesn't count those.
- Plants A1-A5,A8,A9 (model version, review count, ListId, activity number, reversal distinct, comments, ListId diff) all noticed. Viewer F1,F3,F5,F6 noticed, F2 (name of the buttons) not: assertion added to subsenses.test.ts.
- sena-3: 8 parents in one commit, 3 definitions with two nulls. Nothing else. Upgraded from batch 22's file, so that is the upgrade test from batch 22.
- 704b23033: FieldWorks' texts of a sense were lost when Lite had merged it into a sense that is in another word by now (undo of another merge on another device). MergeSync.WithMergesOfLite looked for the target where the snapshot has it. Older than batch 23 (#288 family): belongs there too. Red: 25 of 25 repeats of random history 2/81, and the new directed test; green after.
- Plants B2, B3 (hang in liblcm), A6, A9, A10 noticed; A10 only with the new test.
- CI 52645620617 Sync checks: 2 replays had the new echo SetSenseParentChange x10/x3, exactly the senses in the known LexSense.(owner) lines. Added to the same known failure.
- Head 04bbbca87, pushed. CI for it: 52662088468 (Fork FwLite), queued. Batch CI still open at hand-back: webkit 1/4, 3/4, 4/4, Sync simulator, FW Lite E2E.
- Open: an older reviewed-mark app (model version 7, no subsenses) marks words whose parent change it can't read; after its upgrade those need another check. Only if the mark goes out before subsenses.
- Open: the mark also has to go out after or with everything whose first sync writes to words (custom texts, variants).
- A word deleted, synced and then restored comes back in FieldWorks without its tree (test ARestoredWord expects it).
