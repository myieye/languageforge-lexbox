# undolinks: not worth it, no fix built
- Branch claude/lab-undo-links-on-batch26 (on b61387e11): two tests that show why, both pass. No product code changed.
- ReversalLinksOfUndoneMergeTests: small histories through the real sync. Full table (3 min, not in the committed test): 486 histories, 249 with the other meaning linked at the undo: 21 links should go, 228 stay. 6 of 181 sets of evidence (raw links, CRDT history) are ambiguous, the reported case among them. /tmp/run/ul-table.txt, ul-groups.txt.
- The date of the reversal index would decide all of those, but OfflineReversalLinkTests (real FLEx Bridge): a link made offline before the merge and sent after it, plus one edit by another FLEx user, gives the same links and date as no link at all. When both sides changed the date, the one from before is taken.
- A stored "came from the merge" mark would be wrong there too. Only the Mercurial history knows.
- Words in texts: FW Lite stores nothing about them, so the same rule has nothing to work with.
- The app already warns beside "Undo merge" (UndoMergeNote.svelte), but doesn't name reversal entries. Nor does docs merge-words.md.
- The two red tests stay red. They should state the limit, like CombinedMeanings_UndoneAfterTheSync_LeaveTheWordsInTextsBehind.
- Later: note and docs name reversal entries now, only on the lab branch: #298's line is lane 1's. Tables are in lab-notes/undo-links/ there.
