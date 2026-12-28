# notes-mergereview (independent risk review of claude/merge-dynamic, PR 288; Harmony fork PR 18)

Worktree /home/user/wt/mergereview (local branch mergereview-local, tracks claude/merge-dynamic). Started Dec 28 ~18:15 UTC at d4e0f3c9f.

## My risk list, written from the product code only (before tests, description, notes-mergedyn)

Format / replay
1. UndoMerge names only the entity, not the merge it undoes. A merge dated earlier that arrives late (A->C before A->B) makes the undo take back a merge its author never saw. Same for the authored UndoMerge:Sense of combined senses.
2. After an undo, is `Merged` cleared? Else a later plain delete counts as merged again (FollowMerges, sync). (Cleared in the DeletedAt setter; check JSON order and Copy.)
3. Opposite merges (A->B, B->A), chains (A->B, B->C), three-way cycles: never both gone, same on all devices, combined senses of the losing merge.
4. Merge is a no-op (other deleted, merged itself, loop) but the chosen values of the same commit are still written.
5. CombinedSenses inside Merge:Entry: order with `_comingFirst`, senses that exist only on one side, sense named twice, sense combined into one that the other merge deleted.
6. Undo with commits between: sense moved away stays; things added to the remaining one stay; things added late to the merged one (RememberMoved) return; sense merged since returns.
7. Lists passed on (FromMerged): item both had; item added to the remaining one after the merge and then undo; a json patch that replaces a whole list; item removed in the remaining one, then changed in the merged one.
8. "Deleted together" is recognised by equal DeletedAt: two commits with the same time; DeletedAt setter now keeps the first time (changes every delete).
9. keep-merged reaction: a wanted delete by a v3 app can't be made; old FwHeadless delete; v3 and v4 differ until upgrade; FieldWorks has it deleted while CRDT brings it back.
10. Emitted changes and the delete cascade: anything the merge doesn't know (new kinds of referrers: reversal entries, custom fields) is deleted by the cascade.
11. Links: repeated link dropped, link to itself, loops; unique index swaps in one batch (Harmony delete-then-upsert).
12. The reaction/merge reads every comment thread per merge; per combined sense -> quadratic.
13. Old apps: edits of texts of a merged word after the merge go nowhere (only lists are passed on).
14. JSON: constructor names, null CombinedSenses, $type names; internal properties must not reach the API, FwData snapshot, or the diff.
FieldWorks sync
15. A merge found by heuristics (MergedEntries.Find): word-boundary matching takes "snow" for a form of "snow storm"; senses matched by texts only.
16. MergedTexts: text heuristics with "; " can drop or repeat texts.
17. LexEntryMerge: allomorphs compared only in the default vernacular writing system; MergeObject joins or drops the others.
18. Merge in both sides at once, opposite ways; merge on one side and delete on the other; killed sync between FieldWorks merge and CRDT write.

## State (Dec 28, ~20:00 UTC)
Commits on mergereview-local (not pushed until the last tests are green):
- 24a44fda7 "snow"/"snow storm": MergedTexts.IsFormWith (one text whole, others whole or joined FieldWorks' way). Test failed first. #256 has the same fault.
- 201415855 allomorph's other spelling: MergeAllomorphIntoHeadword only when the allomorph says nothing else. Test failed first (2 of 3 rows). #256 has the same fault.
- 98a327cbc FORMAT: UndoMerge: stores IntoId (undo only if merged into that one). Tests Undo_LeavesAnEarlierMerge... failed first. Links that repeated another when added get DroppedByMerge, so an undo revives them (test Undo_BringsBackALinkThatRepeatedOneOfTheOtherWord, Undo_BeforeWhatSomebodyWroteBetweenArrives failed first).
- c56aa2cb9 FORMAT: Merge: stores Included (what was merged into the source and the combined senses, as the author knew). Unknown merged-here => merge does nothing. Test AChain_KeepsTheTexts... failed first. AChain and AChain_ThatCombinesTheMeanings(annFirst) expectations back to "B stays" (as #224 had in spirit).
- uncommitted: MergedEntries.Find recognises a FieldWorks merge by the allomorph also when somebody went on working (losses 1001/0 and 1060/9), tests MergedInFieldWorks_AndThenChanged_IsStillAMerge (lost a3 before), unit test; H3 test DeletedInFieldWorks_ThroughAnOldServer_AfterAMergeThatArrivesLater.

Mutation (8 planted in LcmCrdt, /tmp/run/mergereview-mut.txt): all 8 noticed (2 to 36 failing tests each).

Changed expectations (task 3): all groups judged right except chains, where the first merger's chosen texts were hidden; fixed by Included.

Five losses (task 4), from /tmp/run/md-cmp-new.txt logs:
- 1001/8 p297, 1041/8 p317: picture added in FieldWorks to a meaning that a sync killed between saving FieldWorks and the snapshot had created. No merge needed (1041/8 has none). Not possible with #180 (snapshot is recorded before FwData is saved).
- 1111/0 s9 s19: undo in Lite after a sync killed before the snapshot; FieldWorks has the merge, the snapshot not, so the next sync takes it for a merge made in FieldWorks. Not possible with #180.
- 1001/0 t31, 1060/9 t329: REAL. FieldWorks merges, then moves a meaning on / edits the combined meaning before the sync; merge not recognised; delete takes comments and what Lite added. Fixed by allomorph evidence.

Speed (task 8): read only. Lookups are indexed after 30 (SnapshotView), so an entry merge is linear; the fixed cost is building that index over the whole table. Each combined sense reads all comment threads (bilinear, only with many combined senses and many threads). Not changed.

Scripts: scratchpad mut.py, seq2.sh, LinksTwoVersions.merge.cs, merge-two-versions.sh (never commit the harness).

## END STATE (Dec 28, ~20:35 UTC)
- claude/merge-dynamic 1245c3e4d (was d4e0f3c9f), 6 commits: 24a44fda7, 201415855, 98a327cbc, c56aa2cb9, bc6eed7a5, 1245c3e4d. Harmony PR 18 unchanged (8027285); its review record updated.
- Stored format now: Merge:Entry {EntityId, IntoId, CombinedSenses?, Included?}, Merge:Sense {EntityId, IntoId, Included?}, UndoMerge:Entry/Sense {EntityId, IntoId}.
- Devin at bc6eed7a5: 3 severe. D3 (undo revives a deleted link) fixed in 1245c3e4d. D1 (existing allomorph => false merge, lossless) and D2 (a merge that does nothing still writes the chosen texts) left, in Known limits of PR 288. D2 is the open format question: chosen texts inside Merge:, or a conditional edit type.
- CI: bc6eed7a5 .NET: only LeavingWhileWaiting_WithdrawsTheRequestOnTheHost red (known, #179). Run for 1245c3e4d: 52378691982.
- Two builds (#267 = wt/breaker-old against this): 12 seeds, final == fresh == upgraded in all. Harness: scratchpad LinksTwoVersions.merge.cs + merge-two-versions.sh (copy the .cs into LcmCrdt.Tests, build, run, delete; never commit).
- Speed probe (small project): moved 125/250/500/1000 = 415/328/619/1515 ms; combined into one = 632/1161/2294/2548 ms. Linear.
- keep-merged reaction: kept. H3 sync test green (old server writes FieldWorks' delete, merge arrives later: word is recreated in FieldWorks, sync settles).
- Not done: the 270 lab histories with FieldWorks after my changes; RandomMergeRecoveryTests (#149/#180); a second reader of my six commits; FieldWorks itself; screens.
- Open, not built: (1) D2 above. (2) delete of the remaining word by a v4 author who didn't know the merge (also every FieldWorks delete that syncs before the merge arrives): both gone, as before. (3) a merge drops a repeated link, then an unknowing v4 user deletes the other one: neither is left. (4) homograph merge in FieldWorks followed by more work: still moves and a delete.

## What the branches above need
- claude/homograph-dynamic: merge 1245c3e4d. Conflicts unlikely outside MergeChangesTests/MergedEntries. Anything that writes `new MergeChange<...>` or `new UndoMergeChange<...>` itself must pass `included`/`intoId` (CrdtMergeApi and EntryMergeUndo do). Tests that merge B into C knowingly after A into B must refresh what the author knows (MergeWriter reads Words.MergedHere).
- Screens (#268 line, when moved): API unchanged (MergeEntries, UndoMergeEntries, GetMergedInto). Activity: UndoMerge has intoId now, Merge has included (ids). A merge can now also do nothing when somebody else merged into the source first: on the device that merges it always applies; only a replay with late commits can turn it into none, so a merged word can be there again after a sync.
- #256/#224/#255 (left as they are): #256 has both Devin faults (snow storm, allomorph spelling) and the unrecognised FieldWorks merge; the fixes are 24a44fda7, 201415855, bc6eed7a5 if that line is ever released instead.
- CI at 1245c3e4d: all three jobs green, first attempt (run 52378691982). PR 288 text and both review records updated.
