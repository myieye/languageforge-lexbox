# ranking (start 22:49)
Today: words matching only definition/example/note are ALREADY last in both backends (tiers of #125). What notes move is bm25's order inside the gloss matches: it counts the length of all columns. FieldWorks and searches of 1-2 letters don't use bm25: gloss matches there go by length of the headword.
Rule: headword matches as today; then word forms elsewhere (lexeme under citation); then glosses, exact first, then by how much longer the gloss is than the search; bm25 dropped; then definition, then example/note/custom.
## Wanted order (before the change)
| search | words (gloss) in wanted order |
|---|---|
| house | bbbb (house), aa (big house) |
| house | longhouse (-), aa (house) |
| house | bbb (a very long gloss with a house / house), aa (houses): several meanings, best one counts |
| house | bbb (hut, house), aa (houses): listed glosses each count |
| house | bbb (hut; house), aa (houses) |
| house | bbb (house), aa (house; hut): the whole gloss first |
| hut, house | bbb (hut, house), aa (a hut, house) |
| house | bbb (fr house), aa (en a big house) |
| ete | bbb (été, also decomposed), aa (eter) |
| HOUSE | bbb (House), aa (houses) |
| big house | bbb (big house), aa (a big house) |
| app | bbb (apple), aa (grapple): less left over |
| house | aa, ab, bbb (all house): shorter word, then alphabet |
| ox, x | bbb (ox / x), aa (foxes): short searches the same |
| house | lexeme form housing.. under another citation form before an exact gloss |
| house | aa (house, long definition), bbb (house, none): other fields don't count |
| house | bbb (a very long gloss with house), aa (only in the note/definition) |
| paging: pages of 1 give the same order as one list, index of entry too |
## Result (23:55)
#125 7fa111184 (rule), merged up: #126 2df719e1f, #127 48d4e7db2, #162 888d02068, #321 8833a806d, #397 deddf4a71, #398 e809c5752 (note test), #192 e9434289a, lab 806f0d738 (plus demo: lab only, since its ranking lives on claude/demo-answers-like-backend).
Exact below longer: CRDT 34 -> 0 of 63, FieldWorks 44 -> 0. CRDT/FieldWorks order differs: 62 -> 0 of 250. Notes move: 41 -> 0. Random fuzz 348: same words; other order 120 -> 65, all looked at start with an emoji word (SQLite length counts 1, .NET 2).
linq2db can't take Min over json_each inside a collection: the function reads the whole gloss JSON.
Conflicts when merging #125 up: FwDataMiniLcmApi, Sorting, EntrySearchService; script ranking-resolve.py. Harness RankingFuzz.cs, RankingSpeed.cs.
