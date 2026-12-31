# reader30-lane2: fresh reading of what lane 2 adds over everything (61408af01)

## My own list, before reading tests or descriptions

1. Index upgrade: FTS table dropped and refilled? when, how long, killed half-way = empty index and never refilled? old app writing rows with fewer/more columns
2. Index after: note edits, sense/example changes, sync (batch), delete, restore, merge, undo, picture/ws changes, ws order changes
3. Rich text notes: null, empty, several spans, sorted by culture/normalised NFD the same as search text
4. FwData vs Crdt: same words for the same query; same order; ties
5. Order: paging stable; total order (id last); null headword; rank with filter only; index-of vs list
6. Special: `"`, `*`, `-`, `%`, `_`, `\`, one/two letters (trigram FTS?), only diacritics, only spaces, NFC/NFD, RTL
7. Filters combined: field filter+search+task+saved view; not-equals on no value; values with commas/pipes/parentheses in Gridify
8. Demo api filter vs backends
9. Drafts in WebKit

## WebKit drafts "keeps the last state": TEST fault, no text lost

Both failures in 52868733592 (and lane 1's 52866123501) are the 60 s limit running out at two unrelated places (a click, a wait), no assertion about text. 15 words take 23-36 s in Chromium, 54.2 s in WebKit on CI when it passes (52862195915) and 54.2 s in real WebKit here, where it passes. Fixed by lane 1 on #390 cbbec92af (test.slow()). -> merge into lab-reader30-lane2.

## Reading

- SearchIndexStaysCurrentTests compares every column with a rebuilt index except Note and CustomFields (the columns that came later)
- "Equals" on Example translation: `=` compares the joined translations of one example, so an example with two translations is not found by either. Both backends; demo differs. (#397)

## Results

- FAULT 1 (#397 878e0f03a): "Equals" on Example translation missed examples with two translations (both backends). Uses `#=` now, which looks at each text.
- FAULT 2 (#127 67ef0b50a, older than lane 2's additions, also in everything): after "more results" that fit on the screen, the first row of the next lists is cut off by 14 px until one scrolls. virtua keeps a "pending jump" of a smooth scroll that had no room to move. Merged up #162 #321 #397 #398 and the lab. NOT merged into #301-ish side branches (keyboard-word-list, letter-bar, sort-by-gloss).
- Fuzz (SearchEqualsScanTests, new): random edits, then words, count, pages of 3, index of entry, rows by gloss = plain scan. FwData 53 seeds, CRDT 13 seeds: only "Equals" differed. Left: FieldWorks finds the homograph number ("1"), Lexbox doesn't (older).
- Index histories test left out Note + CustomFields columns: added, passes.
- FAULT 3 (#396 bd948c768 with #354): 320x568, a new comment left the drafts/conversations with no height, unreachable. CI 52876334741 red for it in both browsers (webkit 2/8, chromium 1/3). They scroll as one when < 96 px are left. webkit 3/8 there = the drafts time limit again.
- Plants (10): unnoticed: best language of a gloss (#125, test 511f5acf4), "Not equal" kept (#397, test), second language of a note in the reason line (#398, test). Noticed: inside-word rule, notes in gloss rows, definitions before notes, several ws with "=", title room, wait of the scroll.
- Pull request texts of #125 #127 #396 #397 #398 #401 #402 updated.
- Not done: killed upgrades and older app again (done by readsearch, 34 kills), real phone, whole WebKit suite, speed.
- CI on 64b73f4ad: Fork FwLite 52884482427, Fork UI 52884484945. Local: chromium 173 of 174 (search-more-fields 'from the label Up' failed once: Enter on the button did nothing, before my code runs; 28 repeats pass), vitest 2240, FwData 377, CRDT 393, svelte-check, eslint.
