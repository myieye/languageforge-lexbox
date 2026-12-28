# Notes: mergedyn (merging words on emitted changes and reactions)

Worktrees: /home/user/wt/mergedyn (claude/merge-dynamic, on claude/variants-dynamic), /home/user/wt/mergedyn-old (#256 at 63303ffa4, read only, for loss numbers).
Step 0 done: #282 merged into claude/dynamic-changes = a8e631120, 162 tests green, #281 description updated, CI started by hand.

## What could break (written before any code)
1. Opposite merges on two devices: both words gone, or a loop of MergedInto.
2. Chains: A into B while B into C (both orders of time). B gone when A arrives: contents must not end in a deleted word, chosen texts must not be hidden.
3. Same word merged into two words: contents in one, texts in the other, meanings twice.
4. Undo after later edits, moves, deletes on the remaining word: later work must stay.
5. Undo on another device that hasn't got everything; undo twice; undo then merge again; late second undo.
6. Emitted way back is worked out at replay: a commit between merge and undo changes what comes back. Commits before the merge arriving after the undo.
7. Late commits dated before the merge (new meaning, example, link, picture, domain) and after it, at the merged word.
8. The remaining word is deleted (before or after the merge, late or not), then undo. The merged word is deleted late.
9. Undelete through a patch (restore #143): merge state must end; contents stay in the other.
10. Pictures: never in two living senses, never in none. Late edit/remove of a picture at the merged meaning.
11. Domains, publications, types: undo must not take what somebody else gave; must take what only the merge gave; deleted ones not copied.
12. Comments: SubjectId isn't a reference. Every thread is read.
13. Links: self, duplicate (types/comment of variants), loops through a third word, both ends merged, dropped links back at undo, links to meanings hidden, unique values swap (Harmony PR 8).
14. Cascade: repoints must run before the removals; time-based "went with its word"; depth 64; 500 meanings.
15. Custom fields and reversal links later: what points at a word needs one place.
16. Old app: keeps both words; its late creates at the merged word; its delete of the remaining word.
17. Crash halfway: one commit, one transaction.
18. Activity: one line, must open though the commit touches objects it doesn't name.
19. Incremental = regenerated; tables = snapshots.
20. New snapshot properties must be in Copy(), not in tables, not in the API.

## Design as built (differs from the paper table where marked *)
- Stored types: `Merge:Entry` {EntityId, IntoId}, `Merge:Sense` {EntityId, IntoId}, `UndoMerge:Entry` {EntityId}, `UndoMerge:Sense` {EntityId}. All in version 4.
- `Merge:` checks first, then is all or nothing*: does nothing when the other is gone or was merged itself (chosen texts are written to it), or when links through a third word would close a loop. Before, the contents moved and an empty word stayed.
- Merge emits FollowMergesChange for all that points at it, records what it moved in `Merged.Moved` (id, order, which end of a link), then deletes.
- Links dropped by a merge keep their ends and get `DroppedByMerge`*, so an undo revives the same link (no new Add change).
- Creates call FollowMerges(id, MovedByMerge): also noted at the merged one, so an undo brings home what came late*.
- `RemoveReference`: `DeletedAt ??= time`*: "went with its word" = same time as the word, no reading of history.
- `FromMerged` on words and meanings (snapshot only)*: item id -> the merged objects it came from. The five add/replace changes clear it; they were in the version 4 list already. Replaces GetGivenIds/OnlyFrom (history scans), and is right for adds that arrive late.
- Reaction MergeReactions: passes differences in lists and pictures on, both ways (added, removed, edited), also through chains.
- UndoMerge names nothing: worked out at replay from Merged.Moved + where things are. The author adds UndoMerge:Sense for each meaning the same commit merged, and reverts of texts (from the models before and after the merge's commit, as before).
- Commit order: Merge:Sense first, then Merge:Entry, then chosen texts.

## Coordinator, 16:30 UTC
- links a521afd35, variants d8b477c52, screens cd940bc7c are final. Merge into claude/merge-dynamic. Test: a merge that puts a component's meaning into its complex form (hidden on both sides, kept in FieldWorks). Check that nothing emitted reaches AddEntryComponentChange (nothing emits it: grep). LinkHistoriesTests with LINK_HISTORY_SEEDS; two versions: /tmp/run/keep/links-two-versions.sh. Merge screens must move from #177's old branch to claude/variants-dynamic-screens.

## State 16:45
- Harmony fork PR 18 (claude/reaction-knows-its-author 8027285, draft, on #17), Devin clean, suite 752 green.
- claude/merge-dynamic pushed at 729cd6f48 (CI run 52334825015). Uncommitted then: SyncResultsProcessor (comments and chains after a received merge), an Activity test.
- Loss numbers: lexbox-only random histories (30 seeds x 3 kinds x 12): old 0, new 0 of 1,080. With FieldWorks sync: first version 0 of 227 both; after that new 4 of 300, old 0 of 287: BEING COMPARED run by run (/tmp/run/md-cmp.sh, files md-cmp-old.txt/md-cmp-new.txt). Two have no merge near the loss (picture added in FieldWorks to a meaning after a killed sync).
- Speed 20,000 words (md-speed-*.txt): merge 0.4 s (old 0.24-0.37), undo 0.13-0.25 (old 0.23-0.6), 500 meanings: 1.5 s (old 0.4), undo 2.5 s (old 15.4).
- Scripts: /tmp/run/keep/md-lablines.py, md-synclab.py, MergeHarness.cs.
- PR 288 (claude/merge-dynamic, draft, on #284), head 704090344, CI run 52340253741, Devin launched 17:20. Pairwise comparison: same histories lose the same 4 things in old and new; after fixing DeletedAt the end states of all compared histories are equal. Running: /tmp/run/md-cmp2.sh, read with python3 /tmp/run/md-cmp.py

## Final design changes (18:00)
- `Merge:Entry` {EntityId, IntoId, CombinedSenses: [{SenseId, IntoId}] or left out}. It emits the sense merges itself, so all or nothing (Devin found that a refused entry merge still combined meanings). If somebody merged the two words already, either way round, only the combinations still happen. `Merge:Sense` is stored only for meanings combined by themselves (FieldWorks sync).
- UndoMerge: the author adds UndoMerge:Sense for each combined sense of that merge.
- `MergedHere` on words and meanings: what is merged into it now. Used by the reactions keep-merged-entry/-sense (delete by an app with AuthoredModelVersion < MergeModelVersion = 4 is answered by bringing it back) and by the sync (HasMerged).
- Any way back (plain restore too) takes lists and pictures from the other one: reaction, not the undo. So #143's restore can't put a picture in two meanings. It still brings no contents; screens must offer Undo.
- `DeletedAt` keeps the time of the first delete (setters of 5 models).

## Tests whose expected result changed (all in MergeChangesTests, each better)
Late meaning/example/link/comment/moved item/picture/domain/publication/type go along (6 tests); chains (3); refused merge leaves both whole (2); undo: comments come back after the remaining word was deleted (about 12 cases), late picture comes home (12 cases), domain somebody else gave stays (4), links and examples come back with the meaning (5). Sync: one, UndoneAfterALatePicture.
LinkHistoriesTests' model learned that links follow a merge.

## Loss numbers
- LcmCrdt random histories, seeds 100-129 x 3 kinds x 12 = 1,080: old 0, new 0.
- With FieldWorks sync, same seeds, 270 histories, old against new at 704090344: both lose the same 5, all other end states equal (/tmp/run/md-cmp-result-704090344.txt). Repeated on the final head: see /tmp/run/md-final.out and `python3 /tmp/run/md-cmp.py`.
- The 5: a comment/meanings when FieldWorks merges and then edits or moves before the next sync (merge not recognised), and a picture that FieldWorks adds to a meaning after a sync killed before its snapshot (no merge involved).
- Not run: RandomMergeRecoveryTests (needs #180 and the simulator of #149).

## Devin on 288 at 704090344, both others are in code taken over from #256, not checked, not changed
- MergedEntries.Find: "snow" counts as a form of "snow storm" (HasAll takes whole words), so a move of all meanings plus a delete can look like a merge.
- LexEntryMerge.MergeAllomorphIntoHeadword compares only the default writing system, so an allomorph's other spelling can go.

## What the screens need
- change-summary/merge-undo: only Merge:Entry, Merge:Sense, UndoMerge:Entry, UndoMerge:Sense are left. Drop the cases for Repoint:, TakeMerged:, UndoSenseMergeChange, GiveBackMergedChange, and the grouping of moved objects in Activity. Merged entry = entityId of Merge:Entry, target = IntoId (intoId when stored by an old app).
- MiniLcmJsInvokable.getMergeCommit: `MergedInCommitId` is now `Merged?.CommitId`. HistoryService: `MergeChange`1`/`UndoMergeChange`1` names; the others go.
- SyncResultsProcessor: this branch reports comments and chains; #268's part for deleted merged entries still belongs in.
- GetMergedInto, MergeEntries, UndoMergeEntries keep their signatures, so the pages themselves don't change.
- #268's note on what must be released first: old apps are covered now, the server still goes first.
- They must move from #177's old branch to claude/variants-dynamic-screens.
- #149's custom field merge: ReturnFromMerge/PassOn need a rule for custom fields; CustomTextMerge stays authored (texts). Reversal links are left to the sync as before.

## END STATE
- claude/merge-dynamic d4e0f3c9f, PR 288 (draft, on #284 d8b477c52). CI run 52347174264 green (UI job on 2nd attempt: entries-list.test.ts:441, WebKit). Devin clean at d4e0f3c9f.
- Harmony fork PR 18, 8027285, Devin clean. backend/harmony on the branch = PR 17 + PR 18 + PR 8 (not in either Harmony branch together).
- Final comparison: md-cmp-result-d4e0f3c9f.txt: 270 histories, the same 5 lose something both ways, all end states equal. Lexbox-only: 1,080, none.
- claude/lab-merge-on-reactions was not needed. Worktrees kept: mergedyn, mergedyn-old (has uncommitted lab lines, never commit), mergedyn-harmony. Deleted: md-bin-*, md-sbin-*.
- Open: independent reader; the two Devin points in #256's code; port the screens (list above); RandomMergeRecoveryTests on a combined branch; custom fields; FieldWorks and the app itself not tried.
