# lastreader notes
start 23:56 UTC Dec 28
## What each type must do (written before reading tests/notes)
- Merge: move loser's children+refs to winner, fold fields per chosen texts, loser goes away, all in ONE change (sync can't split). Late edits to the loser must land in winner or be visibly lost; late children of loser move too. Concurrent merges: same pair twice = once; A->B & B->A must not lose both; A->B, C->B both keep; A->B, B->C chain.
- UndoMerge: puts loser back with its own children incl. later added ones; not undo other merges; idempotent; undo of something never merged = nothing.
- DeleteWithMerged: delete X and what its author saw in it; what the author didn't know must survive. Delete by old path (Delete:Entry) likewise conservative.
- Wrong possible: depends on device-local state at write; order of commits; missing entity; unknown field in Edits throws => project won't open; $type order; property order; Included stale; undo+redo; Edits overwriting concurrent newer text.
## 00:20 read product code. Worktree /home/user/wt/lastreader (branch lastreader-local at 3a70fba68)
Checked in Harmony source: cascade is staged, a throw from a NEWER author drops all of it and is replayed on upgrade (FindOldestSkipped) => Edits of newer app OK.
Leads: (a) MergeChange.ApplyEdits writes texts of a sense NOT in combinedSenses although that got an unknown merge (undo checks per target, merge doesn't). (b) a later model version that lists a type that can be in Edits doesn't replay Merge:/UndoMerge: (invalidate query is by top $type) => rule/test. (c) UndoMerge:Sense as stored type: could be emitted by UndoMerge:Entry; judged not worth it.
## 00:45 candidates found by reading
1 LOSS: chain A>B>C, Ben (unaware of merges) deletes B and C: B.IsDeletedToo so C's delete undoes nothing, A gone though nobody deleted it. Fix: recurse into what is deleted too (MergeReactions.UndoUnknown).
2 delete of B undoes x1>a1 of a meaning that only came with A: over-undo. Fix: skip senses in Moved of what comes back.
3 MergeChange edits of a sense outside combinedSenses hide an unknown merge's text. Fix: same per-target rule as undo + Included of all edited.
PR18 still needed: CreateEntryChange + HomographReactions on claude/homograph-dynamic (AuthoredModelVersion >= HomographsModelVersion).
## 00:20 fixes 1-3 made in worktree lastreader (uncommitted then), tests failed first. MergeChangesTests 222 green. Lab: LastReaderLab.cs (never commit; needs RandomMergeTests partial -> revert the 'partial'), running from /tmp/claude-0/lab1, output /tmp/run/lr-lab1.txt (seeds 2000-2039 x 12 x deletes+texts). Sync tests /tmp/run/lr-sync.txt.
Next: commit, push, CI, baseline of the lab without the fix (count how many it finds), merge up to homograph-dynamic, PR18 + 288 text, Devin once.
## 00:27 pushed 44950e0e3 to claude/merge-dynamic, CI 52415375268. Harmony PR18 Why corrected. Baseline lab on old code: 20 seeds x 12 deletes: 0 found => random check is blind for the chain loss; ChainLab (keep/ChainLab.cs.txt, 1080 cases) running from /tmp/claude-0/lab2 -> /tmp/run/lr-chain.txt.
Then: merge up to homograph-dynamic (merge-tree clean), 288 text, Devin once, remove worktrees lr-old, lastreader's lab dirs.
## 00:47 CI 52415375268 at 44950e0e3: UI only entries-list:441 WebKit (known), .NET only SearchIndexStaysCurrentTests.ASaveReadsTheIndexOnce(words 1) (2 reads, not touched by this change) -> both rerun. Labs in batches: /tmp/run/lr-labs.txt; chain lab /tmp/run/lr-chain-new.txt, old code lr-chain-old.txt. PR text: python3 /tmp/run/lr-288.py LAB=.. CHAIN=.. END=.. then PATCH lr-288.json.
Merge upward prepared uncommitted in /home/user/wt/lr-homo.
## 01:10 SearchIndexStays test: cause = another test's ClearAllPools; a new connection reads EntrySearchRecord_config. Fixed on claude/faster-search-table, merged into my line. Labs: 80 seeds x 12 = 960 histories (480 deletes+undo, 480 texts) all pass. ChainLab new code: 0 problems so far.
## 01:22 pushed 143640cea to claude/merge-dynamic (CI dispatched). ChainLab new: 0 of 900. Devin at 143640cea: 1 severe (Dan knowingly deletes B with A while B went into C; unaware Ben deletes C: A comes back) = real by reading, nothing lost, left as known limit. Homograph merge 019ea3818 local in lr-homo, tests running, then push + CI there.
## 01:35 homograph-dynamic pushed 019ea3818, CI 52422094060. merge-dynamic CI 52421016161. 288 text published (lr-pub.sh "<END>"). After CI: update CI line in 288 and 293, remove worktrees lr-old, lr-homo, lastreader; hand back.
## END 01:47 UTC. merge-dynamic 143640cea, homograph-dynamic 019ea3818, faster-search-table 263023afc; #288 and #293 CI green, first attempt. Texts of 288, 293, Harmony 18 updated; 282's description not. Worktrees removed. ChainLab: old 5 problem lines in 900, new 0. Labs kept: keep/ChainLab.cs.txt, keep/LastReaderLab.cs.txt.
