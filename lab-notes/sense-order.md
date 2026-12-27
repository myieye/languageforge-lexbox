# Second sync changes the order of senses: what really happens

Two separate causes, both already on develop. PR 189 is not the cause.

## A. The one the random test found: a sense with subsenses moves within its entry
- Smallest case: FieldWorks c(d),a (d is a subsense of c). FW Lite moves c below a, so its list is d,a,c.
  Sync 1: FieldWorks a,c(d), FW Lite still d,a,c. Sync 2: FW Lite becomes a,c,d (1 change there, 0 in FieldWorks). Sync 3: empty.
- Cause: FwDataMiniLcmApi.InsertSense moves the LibLCM object with its subsenses. DiffCollection.DiffOrderable sees only c as moved, so nothing puts d where FW Lite had it. PR 138 describes this as its rule.
- Same result on develop (a4187395b): LabSenseOrder.OneDrag, 16 cases, 13 as on 243; the other 3 hang there (fixed by 138).
- Random test: seeds 1-5000, ODD=0: 15 seeds (first 225, 850). Default ODD=1, seeds 1-2000: 10 (first 53, 449). It looks rare only because the test skips lists with a subsense above its parent.
  Seeds 1-12000 classified: 566 of 330,981 entry checks wrong, all with a sense reordered within its entry whose nesting stayed; 524 with a subsense above its parent, 42 others.
- Every single move in every tree of 2-5 senses (1042, LabSenseOrder.EveryDrag): 40 without subsenses all kept. Of 1002 with: 551 kept, 119 corrected at sync 2, 332 undone completely at sync 2. Never a FieldWorks change at sync 2, sync 3 empty.
- In 82 of the 551 another sense than the moved one got a new parent in FieldWorks.
- Harm: settles, both sides equal, nothing deleted. But it does undo an order set on purpose in FW Lite: moving a first subsense to just above its parent is undone each time, because in the flat list it equals moving the parent down.
- Options, none built (138 chose the rule and its tests fix it):
  1. Keep it. Recommended until senses have a real hierarchy (246).
  2. Take a subsense out when it has to stand above its parent. Small, but FieldWorks loses nesting that FW Lite users can't see.
  3. Follow the flat order always. Loses more nesting.
  4. Read FieldWorks' order back in the same sync. Same result one sync earlier, costs another read.

## B. Found on the way: two senses get the same position (PR 260)
- Needs moves in the same entry on both sides before one sync. OrderPicker.PickOrder took previous + 1 without checking siblings.
- Sync 2 then changes FieldWorks too, and a subsense nobody touched can lose or change its parent.
- Proof on develop: LabSenseOrder.SharedPosition with SORTED=1, 20 of 20 entries.
- LabSenseOrder.BothSides, 20 seeds, 60 rounds followed up, on 243: FieldWorks changed at sync 2 in 22, sync 3 not empty in 10, 2 entries still different after sync 2. With 260: 0, 0, 0. With 17 instead: 0, 0, 0.
- 260 and 17: 260 never writes a sibling's order, picks only when a change is authored, replay code unchanged (tests). 17 does all of it and more; conflict in OrderPicker.cs, take 17's file and call Place in PickOrder_NeverPicksTheOrderOfASibling. Tried on claude/lab-sense-order-17.
- Still open with 260 alone: positions that are already equal or that two offline devices both pick; pictures.

Lab branches, never merge: claude/lab-sense-order, claude/lab-sense-order-17.

PR 260 is at f43358fb9; its .NET tests on CI pass (run 52032293824). Three swap cases in UpdateEntryTestsBase now expect 1.5, the same edit as in 17.

## C. Independent review of PR 260 (December 27)
- The worktree wt/orderdev was gone; recreated from the pushed branch (f43358fb9). wt/orderlab is a throwaway copy of claude/lab-sense-order.
- Replay: only CreateSensePictureChange picks while replaying, with the List overload, unchanged. All others store the number, so versions agree.
- Fault 1: "previous only" means "put last" in a sync. f43358fb9 put the item directly after previous: A,B,C,D, FieldWorks moves B last, FW Lite moves D first, result D,B,A,C. develop: only half the time (by id). Fixed: go past the taken position; a deleted neighbour still means "directly beside".
- Fault 2: the moved item counted as its own sibling, so a move both sides made changed the order. Fixed: movedId.
- Simulation (scratchpad/ordersim, real DiffCollection), 200,000 syncs, lists worse/better than develop: first version 11,772/6,032, now 4,118/11,724. Going to max + 1 always would be 4,608/23,017, but changes picks that aren't taken: a possible follow-up.
- PR 17's Place has fault 1 too (by reading). It must take over the rule when the two are merged.
- The old sync test scenario runs into the PR 138 hang with the new rule. New scenario found by LabSenseOrder.Find (not pushed). Hang spots, develop/first/now: 984/978/998 in BothSides, 2752/-/2902 in Find. Merge 138 first or together.
- Component and writing system neighbours that were deleted become null in MapAsync, so there "deleted" counts as "put last".
- Devin (at 0515fe3a5) found a fault in my first fix: just past the taken position can be between a sense and its subsense, so FieldWorks nested the moved sense. Final rule (9b432f877): put last or first and taken = the outer end (max + 1, min - 1). Only one Devin review was asked for, so 9b432f877 itself has none.
- Final numbers, develop/final: sync 2 changes FieldWorks in 9/0 of the followed-up rounds and 118/0 of 8,208 cases; unintended parents 749/672; hang spots 984/987 and 2,752/2,782; simulation worse/better 3,991/14,658; late devices, missed places 37,115/8,382. These replace the figures above.
- LabSenseOrder.Find and the picker switch (PICK=develop|branch|mine|outer) are in lab-order-review.patch in the scratchpad, on top of claude/lab-sense-order. Not pushed.
- CI of 9b432f877 (run 52040511351): .NET and unit tests green, viewer UI job still running at 02:06 UTC.

## D. Second independent review of PR 260, at 9b432f877 (December 27, 02:07 to 02:45 UTC): nothing severe, no code change
- "No next id" in DiffOrderable: null only if no later item is stable. Moves run front to back, so later items are placed behind it afterwards. No previous id is always index 0. The viewer goes the same way (UpdateEntry with before/after). Senses and examples pass the id of a deleted neighbour on, so they stay beside the other one.
- Exception, confirmed by a test: MapAsync in the component API turns a deleted neighbour into null, so the component jumps to the end if the position is taken (0,5,2,3,4 expected, 0,2,3,4,5 found; develop at most one place off). Rare: 359 against 354 wrong lists of 2,880 provoked ones, develop 380. Writing systems do the same in code, but can't be deleted. Left open, in the description. Fix: `?? OrderPicker.Gone` in four places, with a test, in 28c40aecc.
- New seeds, develop/260: BothSides FROM=7001 SEEDS=12: sync 2 changed FieldWorks 13/0 of 72 rounds, sync 3 not empty 4/0, still different after 12 syncs 2/0, hang spots 1244/1231. AddsAndDeletes (new) FROM=9001 SEEDS=8: 5/0 of 48, shared orders 233/0, nothing lost or resurrected. Components (new): shared 252/0. Simulation from seed 1,000,000: worse/better 4,028/14,850; late devices, missed places 37,271/8,508.
- The new tests are in lab-order-second-review.patch (scratchpad), on claude/lab-sense-order; it includes lab-order-review.patch. PICK=outer is the final rule. FIXNULL=1 tries the component fix.
- #17's Place does have fault 1: with its code, 9 tests of 260 fail in the merge, 3 of them real syncs. Solved merge: claude/lab-order-17-merge (28c40aecc). What 17 must take over is in 260's description. 17's branch is unchanged.
- Devin at 9b432f877: clean (the listed bug has head_sha 0515fe3a5). CI run 52040511351: all three jobs green.
- Not tested: BothSides on the 17 merge (it lacks 138 and can hang), real projects, Send/Receive.
- The simulator branch (claude/sync-checks-5-simulator) lists a sense added in FLEx that gets a taken position as a known failure. 260 may fix it, and that list is strict, so check it when merging. Not tried.
