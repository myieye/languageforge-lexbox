# seen407: a merge records what its author had seen (design, before any code)
**Question to answer exactly:** for each edit of a merged word or meaning, had the author of the merge got it? Per edit, not per device.

**Recorded:** `Seen` on `Merge:Entry` and `Merge:Sense`: the ids of the commits that edited the words and meanings that the merge joins or gives a text (the same ones that `Included` is about), as far as the author's device had them. Read when the merge is written, by the same function that later asks "what edited this?" (also edits inside other merges and undos).

| | A: commit ids of those words (chosen) | B: Harmony's SyncState | C: the texts the author saw |
|---|---|---|---|
| Exact | yes, whatever arrived in whatever order | no: "newest per client" says a missing earlier commit was seen (fault 8 leaves such gaps; so do a restored file and two copies with one client id). Its hash and count show that something is missing, not what | no: the same text typed twice, or typed and taken back, can't be told apart |
| Size | 39 bytes per edit of these words. 50 devices or a long history don't matter. sena-3: 1 commit per word, at most 3. A word edited 200 times: 8 kB | about 140 bytes per client: 7 kB with 50 devices, in every merge | the texts again, in every merge |
| Privacy | nothing new: ids that everybody in the project has | tells everybody which devices exist and how current each author was | texts that somebody deleted stay |

**Where:** property of the change, not extra metadata of the commit. Metadata holds only strings, and is about the commit; `Included` ("what the author knew") is already in the change, and the two belong together. One list per merge; the meanings that a merge of words combines use the list of that one.

- **Old apps / old server:** an app without `Merge:` keeps the whole change as OpaqueChange, the server as ServerJsonChange (extension data, jsonb sorts properties). Neither drops properties. To be tested: round trip through both, property order of Postgres.
- **FwHeadless:** records what its CRDT had. The person in FieldWorks hadn't seen that, but this same sync carries those texts over, so they are dealt with. What arrives later is late, exactly.
- **Undo:** needs none; the word has its own texts again. **Redo** is a new merge with a new list, which has what was typed in between.
- **Two people merge the same two words:** only the first counts, but somebody who merged too and left a text out has decided about it. So: seen by any of these merges.
- **Missing (only test builds):** nothing counts as seen. A text that was left out can then come back beside the other: visible, not hidden. No extra code.

**What goes:** order of arrival (rowid), clocks, "sent or not" as a sign of what was seen: for texts in the merged word all of it.
**What stays:** (1) who writes: whoever sends their half later, so that not everybody writes the same. Undated commits are only the to-do list after an interrupted sync. (2) An ordinary edit of the *remaining* word later than the merge has no record, so whether its author had seen the merge is still told by which was here first; exact unless a sync was interrupted. (3) KeepBesideTakenAlong compares texts.
## State 23:32
- #288: c2162bd89 pushed (record, 355 tests pass), merged into merge-dynamic-screens-base 0b82bee6d and merge-dynamic-screens (#298) 82b8c5bcd, both pushed, and into r407 (cf02c9fba, local).
- #407 r407 LateEditsOfMerged.cs uncommitted. Red on the old code: interrupted + typed first, both who merged (2), order 15 with interruptions. Runs: /tmp/run/seen407/t.sh, hist.sh (table.md)
- Found while building: somebody's commit can have the date of THEIR Lexbox sync when it comes nearby, so "undated" misses it. When the merge is what is sent, all stored edits of the word are compared with the record.
- 23:42 #407 pushed: 400bcb699. 106 tests; 160 random orders (half with interrupted syncs) 0 wrong; killed-before-write 158 kept. Plants running from r407 (plant.py restores the file). Lab branch in /home/user/wt/seenlab, 288 part picked, 407 part next.
- 23:52 lab: 516 of 517 pass (1 skipped?) at f49ae3c67 in seenlab, not pushed yet. PR texts drafted: /tmp/run/seen407/new407.md, new288.md (placeholders PLANTS CIRUN). CI: 288 53057237531, 407 53057239530
- 00:10 lab pushed f49ae3c67 (683 merging/restore/history tests + 516). Plants 0-4 all noticed; 5-7 running. Then: PR texts, CI results, remove worktrees seen288 seenlab, done.
## FINAL 01:00
- #288 c2162bd89 (CI 53057237531 green), base 0b82bee6d, #298 82b8c5bcd (CI 53062072909), #407 6b303e462 (CI 53062070387; before it 400bcb699: 53057239530), lab claude/lab-merge-records-seen c443fa623 (CI 53062068047; before it 53059419181). PR texts of 288, 298, 407 updated.
- Design held. Commit ids in `SeenCommits` of the change. Plants: 8, all noticed now. Killed before the write: 158 kept, 0 hidden in B. 160 random orders, half interrupted: 0 wrong.
- Open: an independent reader for the field (permanent). Lab: own edit of the remaining word + merge dated on arrival + app closed right then: that text isn't put back (order of arrival is asked only for undated commits). All 7,036 histories and real FieldWorks/Lexbox not run.
- 00:55 (clock of the container) CI found a fault in 400bcb699: what the author of ANOTHER merge of the same word had seen counted, so a text stayed hidden (random histories with FieldWorks). Fixed in 44227a821 (only the merge that counts), lab 01f923129. CI 53065102380, 53065099582. All 7,036 histories running -> tableall.md. plantc.out. new407.md must be patched after that
## REALLY FINAL
- #407 44227a821 (CI 53065102380 green), #298 82b8c5bcd (green), #288 c2162bd89 (green), lab a1fcb6282 (CI 53071700428 queued; 01f923129 failed only StoredFormatAuditTests.WhatAMissingMemberCountsAs, new field accepted in a1fcb6282). All 7,036 histories on 44227a821: 2,120 kept, 0 gone. 60 histories with FieldWorks: 0 hidden.
- Limit taken on purpose: two people merge the same pair at once, one leaves out their own text: it comes back, visible, with the message.
