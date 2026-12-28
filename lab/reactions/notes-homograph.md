# Notes: homograph (numbers by a reaction). Started Dec 28 17:40 UTC
Worktrees: /home/user/wt/homograph (claude/homograph-dynamic, on claude/merge-dynamic), /home/user/wt/homograph-harmony (claude/lookup-by-key, on claude/reaction-knows-its-author).

## 1. What could break (written before any code)
1. Two people add the same word offline: both 0, or both 2; or numbers differ per device by arrival order.
2. Late commit between others: a create/delete/rename dated earlier must renumber what comes after, equal to a rebuild.
3. Delete one of three; delete down to one (must be 0); delete the last.
4. Restore (by patch and by create again): number taken in the meantime -> duplicate.
5. Merge/undo: merged word leaves the group, the other's headword may change in the same commit; undo joins again. A delete by an old app answered by keep-merged-entry (leave then join).
6. Headword or morph type changed: leaves one group, joins another, in one commit with a number patch from FieldWorks after it.
7. Default vernacular changed: every word gets another key; a wave of changes to FieldWorks. LibLCM uses HomographWs, not the default vernacular.
8. Words without a headword: LibLCM's "???" must not be one big group; stays 0.
9. Import of 20,000 words: a lookup per word; import must keep FieldWorks' numbers as they are, also odd ones.
10. Group of 500: a change of each, and a reaction to each emitted number (500 x 500).
11. Old app beside a new one: it writes numbers itself, knows no reaction, reads a create without a number.
12. Old projects: a rebuild that numbers history again changes everything and pushes it to FieldWorks at the next sync.
13. FieldWorks' chosen order arrives as one patch per word: in between there are duplicates; the reaction must not "repair" these (words without a patch would move).
14. Sync loops: CRDT says 1, FieldWorks corrects to 0, every sync again.
15. Pass 2 of the sync: LibLCM corrects after every single number, so several numbers of one group come out in another order.
16. Reaction reacting to its own numbers: loops, depth cap.
17. Lookup by key: must see the cascade in progress, not return entities that no longer have the key, same for incremental, batched rebuild and late commits; sorted.
18. Default writing system or morph types missing (old project, half synced).
19. Morph types with the same SecondaryOrder (stem and root) are one group; Unknown = stem.
20. Commit objects/tables: number in table = number in snapshot; search table and activity.

## 2. LibLCM (source of the referenced package's commit da7140f0) in short
- Key: HomographFormKey = citation form, else lexeme form, else first allomorph, else "???", in LangProject.HomographWs. No trimming, no case folding, no affix marks, `==`. HomographWs is set once; a new default vernacular doesn't change it. FLEx's writing system dialog asks, and only on yes sets HomographWs and renumbers all.
- But it renumbers (UpdateHomographs) only when the DEFAULT VERNACULAR alternative of citation/lexeme form changes, or the morph type, or on delete/merge.
- Group: same key and same SecondaryOrder of the morph type; no morph type = stem.
- Leaving (rename, delete): the rest are renumbered 1..n in their order; one left -> 0. Joining: lone 0 becomes 1; the new one gets the first unused number, else count+1.
- CorrectHomographNumbers (FwData bridge calls it after each create/number): valid 1..n stays, a gap is filled by a word with 0, else all are renumbered in their order (ties: cache order).
- Setting two numbers of a group one after the other through the bridge fails: after the first there is a duplicate and everything is renumbered.

## 3. Designs
A. (chosen) Number stays in the entry. Reaction acts only on EVENTS, as LibLCM does: leave, join, restore, and a number that somebody wrote (sync): it is kept, only the one who had that number moves (takes the old number of the first, so any order of patches of a permutation ends right).
B. Derived: each entry remembers the number it was given ("wish"), and the reaction recomputes the whole group from wishes + commit order at every event. Self-healing, but on paper it fails point 1: a word without a wish at place 1 while FieldWorks swaps 2 and 3 (only those two get patches) ends behind them; so wishes must be set by reactions too, and then it is A. It would also repair all odd groups at the upgrade rebuild = the wave we must not have.
C. Computed when read (SQL window function), nothing stored: a chosen order needs storage anyway, the sync and links need it, every list query pays. Dropped.
Lookup: L1 (chosen) keys hashed to a Guid and stored with the snapshot's references: no new column, no migration, the existing index, batched rebuild and late-commit views work unchanged. L2 new column/table with keys: migration in every app, another index; only faster for a single edit.
Upgrade: changes authored before model version 4 replay without the reaction (AuthoredModelVersion, Harmony PR 18), so the rebuild changes no number.

## 4. Found by random syncs (RandomHomographSyncTests against real LibLCM)
- One patch per word can't carry FieldWorks' numbers right when Lite changed the same group: a number belongs to the headword the word has in FieldWorks, and Lite may have given it another. FieldWorks' chosen order got lost that way (3 seeds of 25). So the entry sync ignores numbers now; `HomographSync` compares whole groups after each direction and writes the few that differ.
- LibLCM's lookup of homographs is stale until the project is opened again when HomographWs isn't the default vernacular: it then leaves some numbers wrong itself. Both sides still end equal.
- Imported numbers aren't touched, also duplicates (create with a number = import).

## 5. State (18:45 UTC)
- Harmony fork PR 19 (claude/lookup-by-key 8f2ddaf, draft, on #18): GetObjectsWithKey / GetLookupKeys (keys hashed into References), IsDynamic, type lookups remembered per replay.
- claude/homograph-dynamic pushed at d965d0b32: LcmCrdt/Changes/Dynamic/Homograph*.cs, NumberHomographChange, SetHomographNumberChange; FwLiteProjectSync/HomographSync.cs; FwDataMiniLcmApi.SetHomographNumbers. HomographResolver and MergeSync.SyncHomographNumbers are gone.
- Copy Harmony into lexbox: /tmp/run/hg-synch.sh. Speed: /tmp/run/keep/HomographHarness.cs, /tmp/run/hg-speed.sh; results hg-speed-{old,new1,new2,new}.txt.
- LcmCrdt.Tests whole: 1904 passed, 7 verified files changed as expected (updated).
- A single edit goes through all snapshots once for the writing systems and once per headword (about 25-50 ms each at 100,000 snapshots). An index on Snapshots(TypeName, EntityId) and a covering one on (EntityId, References) would make that 0 and a third (synthetic SQLite test); it needs a migration in every app, so not done.

## 6. State (19:30 UTC)
- PRs: lexbox fork 293, Harmony fork 19. PR texts: /tmp/run/hg-pr.md (SPEED and ONE93 still to fill), hg-hpr.md.
- CI at 0409b7e87: green except LiveSena3Sync (saved project knew another version 4; made again from develop's: 1,462 words, 108 homographs, 0 numbers differ, no number written) and the known WebKit long-select.
- #193 merged in a throwaway worktree: #89's morph type test green for BoundStem, Root, Clitic (11 of 11).
- Planted bugs: /tmp/run/hg-mut.txt. Two survivors led to simpler code (displaced word goes to first free; ties), one to a better test (IsDynamic: a restored word before several others), the reaction's order doesn't matter.
- Devin on Harmony 19 at 8f2ddaf: one finding, right: the sample's Word got keys without a model version. Fixed with version 3 of the sample.
- Left for other lines: #226's callback (not on this line): the word list still isn't told about the OTHER words whose number changed, neither after an own edit nor after a received commit. It can't come from the reaction (that also runs in a rebuild), but from the commit: every entry with a snapshot in it, as MiniLcmRepository.GetChangedIds does for merges.

## 7. State (20:12 UTC)
- Heads: lexbox 05c84376c (PR 293), Harmony df08e8e (PR 19). CI started by hand on both workflows.
- Devin on 293 at b07b9d4b8: (1) right and severe: with HomographWs != default vernacular, one CRDT group can be two in FieldWorks, and the reaction pushed the double numbers apart again at every sync. Fixed by taking written numbers as they are; the reaction then needs no IsDynamic, which is out of Harmony again. (2) dry run doesn't show numbers: known limit, in the PR.
- Speed (same machine, one run each): before import 36-44 s, download 24-25, rebuild 17-18, 500 new words one by one 16.5-17.6 s; after 38, 24, 17, 37 s. Per edit +35 to 85 ms at 100,000 snapshots.
- Open: indexes on Snapshots; the word list event (#226); #193 morph type test to add when both meet (theory over BoundStem, Root, Clitic; text in this session's throwaway, see PR 293 "Tests"); default vernacular changed in Lite: LibLCM keeps numbering by the old one until FieldWorks' user agrees.

## 8. End state (about 21:00 UTC)
- Final head: f7ced7f0d (merges 1245c3e4d of merge-dynamic; 190 homograph and merge tests green locally; CI 52381647773 queued f7ced7f0d, not awaited). Before it: lexbox 588aa4614, CI all green, Harmony df08e8e (PR 19). Fork FwLite run 52377734677 on 588aa4614: .NET and viewer unit tests green. Fork Harmony run 52375988468 green.
- Devin on 293 ran at b07b9d4b8, on Harmony 19 at 59ad4e7. The last changes after them have no outside review.
- Random runs: 25 seeds x 2 against LibLCM at 05c84376c, 30 x 2 on three devices, all green.
- Worktrees left: homograph, homograph-harmony. The throwaway ones are removed.
