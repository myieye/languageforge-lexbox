# notes-reader30 (start 02:23 UTC Dec 31). Worktree reader30 made by me from 8f2940bd3, logs /tmp/run/r30
## Own risk list, before the diff
Index column for notes (#398):
 1 a writer path that updates the index only when named fields changed (#192) misses Entry.Note: patch, set-translation change, undo, restore, plugin, import, merge (note joined), late moves, version restore
 2 index opened by OLDER app afterwards: columns missing/extra -> crash on write, or stale notes on next open here
 3 upgrade: table emptied but refill skipped/killed; count compare says "current" 
 4 note writing system added/removed/reordered; rich text notes with spans/objects; notes in ws not analysis
 5 snippet/rank column numbers shifted by the new column (bm25 weights, column filters `{Gloss}`)
 6 custom fields + notes both in rebuild and in incremental update: same text?
 7 only entry notes, or notes of meanings/examples too? both backends the same?
 8 search by one field (headword only) must not find notes; row number / go to entry uses the same query as the list
Order (#125): 9 IndexOf(entry) / next word uses other order than list -> jumps wrong; 10 paging over ties unstable -> double/missing rows; 11 letter finder / filter + query count vs list; 12 gloss list ordering; 13 FwData vs CRDT differ; 14 short queries (<3 letters, no FTS) take another path with other order / no notes
 15 ws of gloss in the exact-gloss test: null/hidden/deleted ws; normalisation NFC/NFD, case, diacritics
Filters (#397): 16 definition is rich text, gloss is string: Missing/empty, whitespace; "is empty" of nested lists with zero senses; and/or across examples; 17 combined with custom field filter: converted filter lost; 18 gridify escape of , ( | ; 19 FwData null collections
#401: 20 swallowed errors hide real ones; loader reused after teardown
#298 texts typed: 21 dialog/notice while the word was merged (moved to survivor) vs deleted; 22 with #399: save refused AND deleted -> double dialogs, or endless; 23 lost connection -> asks again, loop; 24 draft kept for a gone word; 25 notice on page close although nothing typed
Merges: 26 lost lines, duplicated tests, stale generated types, i18n
- 02:50 #162, #191, #321, #397, #398 pushed with 95b9c1057; #192 00ad1b465 compares every column by reflection (#321/#398 don't have that test file). 301 and 352: merged locally (branches r30/301, r30/352), not pushed yet.
- FOUND: SearchResultComparisonTests (new, both backends side by side): words that look the same and match by gloss aren't in morph type order in FTS path (EntrySearchService.FilterAndRank, ": int.MaxValue"). Fix for #125 stack.
- Not from here, only noted: best match descending is ignored by FTS path; ExemplarOptions "a" finds á only in CRDT (viewer uses neither)
- 02:58 #125 d87cbd4bc fix of order, merged up #126 #127 #162 #192 #191 #301 #352 #321 #397 #398, pushed. Tests green in both backends.
- FOUND (viewer plant not caught): typed text in a merged word: "Go to" said the word was deleted; leaving the page dropped it silently. Fixed on #298 + 392, 388, 362.
- 03:09 plants: list by gloss without notes, null check on old column, skip in a newer app's table, FwData custom texts per row: found. "Note" line of the EF path: no effect at all (tracked entity). Viewer: merged state at close: NOT found -> fault fixed on #298. lab-reader30 pushed.
- 03:37 DONE. lab-reader30 101c25566. Proofs: comparison test and sync check of the table both red with planted mistakes. CI of 8f2940bd3: API green; FwLite and everything still running/queued, nothing red so far.
- Known difference, old: "ant" is the start of "-ant" for CRDT but not for a FieldWorks project.
