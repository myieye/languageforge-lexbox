# reader40 (January 1, 15:01 UTC on)
Worktrees reader40 (branch reader40, pushed to claude/lab-batch40), reader40-pr (#298), reader40-pr2 (#341, #302), reader40-plants (throwaway).
## Faults in the cures
- 9b93c2ace: what FieldWorks took out of a word that had come there with a merge was deleted in FieldWorks when FW Lite deleted that word (8 of 38 new cases). Cured in MovedIntoDeleted. Not new: before the cure it was the same.
- df4684806: pictures with new ids could change places. Cured, also on #302.
- 60965d047: the custom text part had no test. Added.
## No fault
- Replay: only afb976b5a changes it, inside model version 4, which release 1 doesn't have. Test builds with merges need a rebuild of their snapshots.
- Cost: merge sources come from IX_ChangeEntities_Type: 0 ms of 130,000 changes. Comments 31 -> 49 ms for 7,000 threads.
- Undo table (UndoInEveryOrderTests, 852 histories, 2 of 10 parts run before the kill, the first 57 of 564 earlier): devices equal, every word back, nothing lost, except when one person merges all three (limit, in fwheadless-merge.md).
## Joining pieces, only on claude/lab-batch40
- MovedIntoDeleted (#385 + #288), ReversalLinks (#233 + #288), CommentSubjectQueries (#354 + #288), subsenses on the merge page (#298 + #308), numbers of others after a restore (#302 + #293).
## Open
- 13: #302 doesn't say that a picture is in another meaning; #272 + #242 recording whose file is missing; #203 + #276 path of a missing recording; edit dialog and bound allomorphs.
- sync-dialog.test.ts: the two checks named in 13 do fail when the fault is put in.
## State at 16:02 UTC
Head 9d1439a89 on claude/lab-batch40: batch 40 + claude/lab-tryout39 (cc6f1d74c) + #288 (773ddec50, recorded only, its commits were here). 724 FieldWorks sync tests of late moves, merges, swaps and pictures green. Everyday part of UndoInEveryOrderTests is 1 of 40 parts.
