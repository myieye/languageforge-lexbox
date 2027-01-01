# notes-citation39 (January 1, 11:11 to 12:20 UTC)
- Branch claude/lab-batch39 from 9b1c1a336, head 638db116b. No CI started.
## Citation forms (eb6d0882a)
- Why it was left out: written as a known limit from the start (#256), reason only in a test of 83dcd64a5: it can be what the other word is listed under. The merge page of FW Lite has the same rule for values that are only filled in. Overruled, because liblcm's MergeObject(src, true) fills an empty one and joins two with a space, and devices (#407) and the merge with the setting off (#391) did it already.
- Parameter withCitationForms is gone. Table in CitationFormsInMergesTests: 64 + 4 cases. 1267 FieldWorks tests with "Merge" in the name and 414 of LcmCrdt pass.
- Heads: #288 ae19f62b9, #298 cc3baac2b, #389 e92b4ee9a, #391 c94957e68, #407 739a27056. #298 was not tested by itself. #256 (older line) still has the old rule.
- NewFieldsInMergesTests said FieldWorks drops the citation form when both have one: wrong, it joins them. The rule that recognizes a merge doesn't look at it.
## Reader of fbd570d7e
- Plants: P1 any move of FieldWorks at any time, P2 any old parent, P3 moves of FW Lite count, P4 deleted examples created, P5 a merge in FW Lite counts as FieldWorks. P4 caught at once, P5 by MergeSyncTests; P1 to P3 have tests now.
- #385 1b1a1116a, lab 343d1ad92, 830b32f45, 638db116b. No fault in the code.
- Small, left: after a sync that was killed the snapshot is old, so a meaning moved back into its old word and deleted with it in FW Lite would come back. By reading only.
- Cost with nothing to rescue: 87 to 450 ms of 3.4 to 4.3 s (4,000 words, 12,000 meanings, 24,000 examples).
- develop only: examples lost = cascade delete between projected tables, cured by 63644ca0e (#123), which is in release 1 too. Example twice = liblcm's Add of something already in the list, cured by AddOrMoveToEnd (7bd0c142f), tested in ExampleSentenceTestsBase.
## Description of #149: batch thirty-eight in, 245,410 bytes. desc.py takes a sixth argument (start of the previous row) without its other filters now. rows.py was not run.
- Release 1 (rehearsal 70c6a1ff8) still has the plain ExamplesOS.Add in InsertExampleSentence, so the doubled example is possible there in an API call; whether a sync reaches it was not checked. It has the migration of #123.
## Second part, 12:23 to 12:45 UTC
- Release 1 at 61e5da092: a sync can't double an example. The plain Add is only reached without a neighbour. A reorder always has one (DiffOrderable keeps one stable, and it is in FieldWorks because "before" is read right before the second diff); an Add is for an example that is in another sense, once. Tripwire before the Add: fires on a direct call, never in 750 random syncs and 302 tests of syncs and moves. Test kept in /tmp/run/c39/ExampleMoveTripwireTests.cs. No branch, no CI. Only a direct API call (plugin, web API) that moves a last example into its own sense doubles it.
- Killed sync: comes back in a unit test with an old snapshot; same data as a second move by FieldWorks, which has to stay (test WhatFieldWorksTookOutASecondTime_StaysToo). Real SyncWorker: 22 interruptions, all right (MergeInForkTests). No cure.
- Lab 4f4160096. Runs, not awaited: Fork FwLite 53139840684, Fork everything 53139843277.
