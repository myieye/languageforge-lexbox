# Reader of #308 at b11fab784

## Own risk list (written before tests and notes)

1. Senses with the SAME position in Lite (two offline devices both add a sense: max+1 twice; old data). Arrange needs C between P and Q, but nothing fits between equal positions: OrderPicker gives P+1 = behind Q. Then every sync writes the same useless change, forever, and Lite never matches FW.
2. First sync / every sync writes order changes on words nobody touched. Only words with subsenses should be affected.
3. FW tree edit + Lite move at once; two devices' offline moves; needs one more sync, but must settle.
4. Leaving senses (deleted / moved to another word in Lite): chain S>a>a1 all leaving, order of promoting decides a1's remembered parent.
5. Restored subsense whose parent comes later in Lite: Arrange says top level, bridge says nested -> disagree for one sync.
6. Cycle: stored parents (restored) could form one; Arrange drops senses of a cycle -> would DELETE them in FW.
7. PrepareSenseTree writes to FW after its entries were read: flat order must stay the same. Dry run must not write.
8. Replayed commits: does any change pick an order at apply time?
9. "Reviewed" goes stale by orders the sync wrote.
10. Direct FW projects: remembered parents live as long as the api.
11. Time: a JSON diff for each of 20,000 words in ReorderSenses; 60 senses.

## Results (07:30 UTC)

- Fault 1 (risk 1), fixed: shared positions. Without the fix 4 of 1,050 random cases differ after one sync and settle at the second; with it 0. bcffa7d9f, comments 235af2380. Batch 25: 43e19d186, c9e818f1a.
- Planted (env R308M, /tmp/run/r308/mutants.patch): A no climbing past a deleted parent 1 failure, B Lite doesn't get the order 20, C no PrepareSenseTree 5, D index 0 rule 7, E restored parents 2, G parent-first rule 2, H my fix 1. F old move rule: 6 of 7 table tests, 11 in total; one hangs in LCM and is stopped after 1 minute.
- sena-3 before #308 -> first sync 8 changes (parents of 8 subsenses, 8 words), 0 positions, 0 in FieldWorks; second and third sync 0. 0e0dc02d7: the same.
- Open 1: SetSenseParentChange and SetOrderChange count as a change for the reviewed mark (ReviewQueries on batch 25). A word with subsenses that was marked before the first sync that fills parents goes stale once. Read in the code, not run.
- Open 2 (Devin, minor): after deleting a subsense that has subsenses, the reorder list offers its next sibling top level places until the next sync; the sync drops that move.
- Lane 3: 33 of 37 without its fix. Now: moved d -> p(q b(c) d) r e, moved b -> p(q d b(c)) r e, new n -> p(q b(c) d) n r e, a>p b>p -> p(q c d) r e.
- Not run: old app or old FwHeadless, FieldWorks, 20,000 real words. Replay read only: no change of senses picks a position when replayed.
- Probes: /tmp/run/r308/Reader*Tests.cs (SEED, CASES, OLD_LIVE).
