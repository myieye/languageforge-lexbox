Wed Dec 30 13:22:16 UTC 2026
## My list of what could go wrong (before coding), riskiest first
1 FixFwData/Chorus doubles a meaning (move x edit): its PICTURE keeps one id in two meanings (as translations did, #369) -> picture taken from the living one, or sync fails
2 picture replaced in Lite reuses the CmFile and changes its path; FW user meanwhile adds that same file to another word -> that word shows the wrong picture (count>1 only guards what the server already knows)
3 file rows: FW deletes the file (FLEx deletes the file with picture/recording) while Lite moves/edits the picture -> row removed, resource deleted, dead link; or file comes back under a new id
4 pending file (commit arrived, file not): pending row -> FW gets path; upload in the middle of the merge (between save and S/R), after a failed S/R, after a restart; path/id pairing; merge of FW edits meanwhile
5 recording replaced on both sides; unresolved recording makes snapshot/FW differ -> "cleared in FW"
6 word deleted in FW x picture added/moved in by Lite; HasMovedIn with pictures; restore with same picture id
7 order of pictures: added first both sides, removed neighbour
8 late Lite edits (after the fork): fork's commit is newer/older than edit: FW value wins twice? delete x add; reorder places; picks; snapshot from the fork must not contain them; HarmonySyncScheduler sync while pending
9 late edits + pending merge abandoned / started over: edits read as FW deletions
10 restart: media rows vs harmony resources; pending row deleted when resource absent although commit is only late
11 file overwritten in FW under the same name: Lite device keeps its cached old file (staleness, by design?)
- 13:34 harness works, first push; media x all, 1/8 per timing running (/tmp/run/bm/survey.sh <out> <timing> <part> [filter])
- 13:58 media full Before (b2), FwLiteDuring (fd2) clean but picture order (known design: replay picks order)
- 14:13 FOUND1: FwLiteDuring + FwLiteWhile: recording-added x word-merged-into-other (both directions): recording on neither side (Before: ok)
- 14:17 FOUND1 also plain text literal-meaning-pt x word merge (late, both directions) = any text new in the merged word that the target lacks
- 14:18 FOUND1 is the accepted limit of merges (offline text edits stay with merged word; tracker 143, 371): not in develop, report only
- 14:42 FOUND2 (real): FwLiteDuringTheSync, sense-with-subsenses-deleted x example-to-other-sense: X0 gone on both sides (Lite's move arrives after the merge that deleted S1). Same expected for sense-to-other-word x other-word-deleted. develop too by reading. Idea: if parent deleted by FIELDWORKS' commit, and FW still has the part elsewhere, nobody deleted it: take it out of the snapshot -> first diff creates it again in the CRDT where FW has it.
- plants: /tmp/run/bm/plants.diff (env BM_PLANT=1..7), build copy in /tmp/run/bm/copy2; UNCOMMITTED in worktree, take out!
- plants run from copy2 with plants.sh -> plants.txt (worktree is clean of them)
- FOUND2 confirmed in fw too. Branch: claude/moved-into-deleted-late (to make, from origin/develop), worktree /home/user/wt/both-dev
- 14:44 FOUND2 fix in /home/user/wt/both-dev claude/moved-into-deleted-late: LateMoves.cs + LcmCrdt/Data/MovedIntoDeleted.cs + LateMoveSyncTests (10 green); checking it fails without
- 14:45 PR 385 (moved-into-deleted-late) draft open, base develop. Next: merge into lab, judge rule for things that vanish, normal-run density, plants
- 14:50 lab merged+pushed, both pairs verified fixed (vfd, vfw). plants 1,3,4 caught, 2 not (path unused on lab?)
- 15:20 pushed; last: other simulator tests + lab sync tests
- 15:48 done; survey results in /tmp/run/bm/*/findings-*.tsv
