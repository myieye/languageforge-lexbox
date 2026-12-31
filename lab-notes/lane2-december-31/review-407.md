# Review of #407 (independent reader)

Worktrees /root/wt/review407 (detached at the branch; push with HEAD:claude/late-edits-of-merged) and /root/wt/review407-lab.

## Own risk list, from the production diff only, before the author's notes/tests/description

R1 commits without a sync date count as "sent": a project on Lexbox that also syncs locally (host/folder) has received commits without a date, so the device thinks it sent other people's merge -> two actors.
R2 KeepBesideMerged writes into a text that two people edited on the LIVING word: no merge needed at that moment. Can put back what somebody took out.
R3 target text now = what a third person wrote after the merge; FindPlace replaces `old` part in it / appends.
R4 killed between the sync and the write; between the write and the 2nd sync; message lost then?
R5 undo: text taken along later edited -> stays in A and is in B (double, not lost). Undo + HasInstead when a person themself typed the merged word's text in A -> undo takes that away.
R6 chains / opposite merges: GetMergedInto follows; intoBefore = state before the FIRST merge of the final target.
R7 A deleted -> Write returns null -> nobody is told.
R8 emptied/shortened late text: edited lacks key -> nothing; shortened "a b" -> "a": IndexOfPart(current,"a") >= 0?
R9 AuthoredModelVersion missing on commits of old apps (default 0?) ok; and an app newer than links but without this code.
R10 message: text says "somebody edited", names no texts; many words -> many toasts; event only while project open.
R11 Activity: commit author = the device's user, no metadata why.
R12 FwHeadless between L and T.

## Found so far (06:00 UTC)

- F1 REAL LOSS: a taken-along text (dated later) replaced what somebody with an OLD app (every released one) wrote offline in the same field of A. New: KeepWhatWasReplaced, done by the device that wrote.
- F2 REAL LOSS: two people write in the same field of B at once; the later one wins there; TakeAlong then replaced the earlier one in A too, though its author never saw it (24 texts in 160 one-language histories). New: LastSeen.
- F3: projects on Lexbox that sync locally: undated commits counted as "sent": wrong device acts, every sync repeats it, a text somebody took out comes back. New: undated only after a Lexbox sync, own=sent, others=received; FindTakenOut.
- F4: "house" counted as present in "guest house": left out without a word; undo of a merge took away a person's own text that ends like that of the merged word. New: IsOnlyInLite, HasPart/HasInstead exact.
- F5: one toast per word (3000 words = 3000). New: more than 3 -> one, to Activity. Reworded; button "Go to word".
- My check: LcmCrdt.Tests/Merging/AutomaticWritesTests.cs. Baseline (author's code, 40 histories each, columns hidden/gone/gone by itself): see /tmp/run/r407-a1.keep.log + r407-a1.log.
- Known, not fixed: merge author = FwHeadless (setting of #389 on) + late edit from an old app: nobody takes it along.

## State 07:05 UTC

- All fixed on #407 at f04555027 (0bd6fff16 message, ccb7c6c6e fixes, 2 small ones); cherry-picked onto claude/lab-review-late-merged 24e5b747e (the two branches share no history for these files, so cherry-pick, not merge). In the lab CrdtMergeApi.AddUsersCommit got a stamp parameter.
- The mark: commit metadata TakenAlong=true.
- Final numbers of my check (25 histories each, hidden/gone/by itself): with 1/103/0 vs without 56/124; old app 3/115/0 vs 65/122; own languages 0/2/0 vs 95/2; own+old app 3/2/0 vs 78/2.
- Author's own histories (with FieldWorks, lab, 20 each): no extra overwritten one left (logs r407-tr3.log). 40 each: r407-tr4.log.
- Why it rose from 10 to 11 and 51 to 56: found with r407-tr*.log and my check: F1 and F2. Not run on exactly the author's old code with FieldWorks to the end (too slow), so the match of each single one is by cause, not by name.
- Limits left: LastSeen knows only what was exchanged in this sync; so an old app's blind overwrite of a text in B that we got in an earlier sync also replaces it in A (7 of 25 histories' texts; all are gone without the feature too).
- Judgement: clearly better than only telling. Keep.
- /tmp/run/r407-plant.sh: 9 plants, result r407-plant.out. r407shot.mjs: screenshots (shots/r407-*.png), needs `eventBus` in **PLAYWRIGHT_UTILS**.

## FINAL 08:25 UTC

#407 head 3d77dc3f4, lab claude/lab-review-late-merged 24e5b747e. Later fix: automatic commits aren't "put beside" themselves (doubled a text; found by the lab's test). Plants 1, 4, 5 weren't noticed at first; tests added. PR: 242 + 18 + 231 pass; lab: 288 pass, 260 sync tests before the last fix.
Trace patch for the author's random test: /tmp/run/r407-trace.patch (not committed).
