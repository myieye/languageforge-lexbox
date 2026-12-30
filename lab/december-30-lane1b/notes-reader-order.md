# notes-reader-order (start 19:53 UTC, Dec 30). Worktree reader-order, branch claude/lab-reader-order (from d15ca4fa9)
## Risks written from the purpose, before the tests
1. Replay: the picker for a new picture runs during replay. It must be exactly develop's. All others store a number.
2. Commits in another order / several devices: stored numbers, so equal everywhere; check after RegenerateSnapshots.
3. A neighbour deleted, moved to another word, restored later: all four lists, and components separately (a removed link becomes "no neighbour" = "put last/first").
4. Equal positions: nothing fits between, nothing else may move.
5. Subsenses: a position between a sense and its subsense gives another parent in FieldWorks.
6. Moves to another word: target list, order there, both neighbours gone.
7. Many items beside a neighbour that is gone: each takes half, a double is used up after about 50.
8. Second sync writes something, or FieldWorks moves something nobody moved.
9. Old app picks differently for its own steps: only its number travels.
10. "Put last/first" (one id null) must be told apart from "neighbour gone" (id unknown).
## Model (console program with the real DiffOrderable and PickFreeOrder; 3-4 items, 0-2 steps in Lite x 1-2 in FieldWorks)
Rules compared: develop, #260, #370 before the newest commit, now, "put last/first always goes to that end", "always directly beside".
- Pairs of items in an order nobody asked for, 193,060 histories (3 items, 1-2 steps each side), neighbour deleted but known / unknown: develop 87,561 / 93,444; #260 78,493 / 84,730; now 77,178 / 76,073; ends 72,645 / 72,224; beside 100,276. So the rule is better than the old one.
- Newest step alone (against #370 before): better 1,447 / 1,649, worse 244 / 448. Worse ones: both neighbours changed sides, a new item is then behind its previous neighbour and no longer behind a third one. Ambiguous wishes. One step each side: better 5, worse 0; 4 items 28 / 0.
- FAULT 1: components give null for a removed neighbour = "put last/first": 83,447 pairs instead of 76,073. Known gap of #260, worse than develop there.
- FAULT 2 (to prove): many items beside a gone neighbour: halving, used up after about 50.
- OrderHistoriesSyncTests (the author's table, now for senses, examples, components too, plus "moved elsewhere"): pictures, senses, examples pass with the rule as it is; components fail in 6 histories (FW Lite removes a component, FieldWorks puts one there: first lands last, middle lands first/last). FAULT 1 proven with real syncs.
- FAULT 2 proven: 70 senses beside one that is in another word share positions (2 of 3 cases).
- Lab branch pushed: 172a5adec (components), a23eb7956 (room), 82a00cf8d (table). #260: same component fix being tested in worktree reader-order-260 (local branch ro-260), then merge into #370 (reader-order-370), with the table there. Room needs #383's MoreToCome, so it is only on the lab branch.
- 9 planted mistakes with an env switch (not committed): results /tmp/run/ro/muts
- Pushed #260 898f731aa (45 fast tests), #370 merge + table (18 fast, 4 table tests passed). Planted 1 to 5 noticed, 6 not (put last goes to the very end when something is nearer: the model has no worse case for it, so no fault). Left: 7-9, sync tests of the lab branch, merge #370 into the lab branch, review records.
- Planted 7 noticed (picker used in replay). 8 (deleted siblings unknown) and 9 (no room) not run, time was up; 9 is the old code, whose test failed first. Sync tests on the lab branch 34/34 (table, many items, moves, random trees, swaps).
- Records of #260, #370, #383 updated. Open: "put last/first always to that end" would be better in 5,647 and worse in 2,281 histories, not built.
