# glosssort (C26), branch claude/sort-by-gloss on claude/letter-bar (225d72be4). Worktree /home/user/wt/glosssort
Why letter-bar: EntriesList +614 lines vs develop, letter finder has to work for this order.
## Design
- GetEntries/CountEntries/GetEntryIndex unchanged, SortField unchanged (no surprise for plugins, REST, FwHeadless).
- New read calls: GetGlossRows, CountGlossRows{Count,WithGloss}, GetGlossRowIndex(entryId, senseId?), GetGlossLetters. One options type GlossRowOptions : FilterQueryOptions (WritingSystem, Count, Offset). A-Z only, no Z-A (option left out).
- Row = entry + sense id; word without meanings = one row without sense id. Row id in frontend "entryId" or "entryId/senseId" (one string: selection, URL, key, index lookup).
- Order: gloss (chosen analysis ws collation), headword (default vernacular), morph type order, homograph, entry id, sense order. No gloss last, by headword, under a heading.
- Filters apply per meaning (same gridify string on rows; a word w/o meanings behaves as today). Search picks words, all their meanings stay.
- Pill lists analysis languages under Gloss. Count = rows ("meanings"). Auto never picks gloss. Preview mode ignored under gloss.
- index: senseId given => exact or -1 (stepping goes on from last place); no senseId => first row of the word.
## Risks
1 CRDT/FwData order or filter differ  2 collation of analysis ws missing/clashing with same-id vernacular ws  3 words lost (no sense, empty gloss, other ws only)
4 index != position in rows  5 same word 3 rows: duplicate keys, 3 highlighted  6 slow 20k/40k  7 filter+FTS+join SQL breaks  8 sense deleted/moved/edited while selected
9 URL with composite id read elsewhere as guid  10 tasks lists/other users of EntriesList unchanged  11 typing into wrong sense after scrolling
## State
5de2e92de backend + shared tests (11 each side). Speed 20k words/40k rows (ms, warm; CRDT | FwData): first page 105|111, middle 236|103, index 278|168, count 45|41, letters 180|160, no-POS filter page 139|124, headword index for comparison 57|64. No migration needed.
Frontend: row-id.ts, loader (countRows, glossOptions), EntriesList, EntryRow, EntryView.showSense, demo api. TODO: playwright gloss-sort.test.ts, i18n, docs, real app, PR, Devin
PR #301 on claude/letter-bar; CI by workflow_dispatch fork-fwlite.yaml run 52465664678; real app tried (CRDT demo, sena-3 copy), shots in /tmp/run/gs-shots; next: planted-fault check, Devin, review record
Devin's 2 findings fixed bae2fcda9; lint fix 481271b02; waiting for last CI run, then put result in PR body (/tmp/run/gs-pr.md)
DONE: 481271b02 green, PR #301 final
