# glossreview notes
Worktree /home/user/wt/glossreview, local branch glossreview -> push to origin claude/sort-by-gloss
## Own risk list (before tests/description/author notes)
1 collation ties and same ws code in analysis+vernacular; 2 count's two queries; 3 filter rewrite wrong for a map (converters, comments); 4 "missing" filters that combine Senses=null;
5 selectedId compared with an entry id elsewhere (delete, restore, copy link, Activity); 6 sense deleted/moved while selected -> focus lands elsewhere; 7 EntryView focus effect on refresh;
8 more-results section uses searchFields; 9 rows for same word share DOM keys / highlight; 10 paging per call sorts everything (speed); 11 Tasks list; 12 analysis ws switched/removed; 13 old link in gloss order; 14 step after filter-out; 15 phone width
## State 08:35
Done locally (glossreview worktree, 4+ commits, not pushed): search per meaning (both backends, demo), match line own meaning, random comparison test FwLiteProjectSync.Tests/GlossRowComparisonTests, Playwright for edit/move/delete/links, docs. task verify green.
Found: parity OK for all filters. Plants: /tmp/run/gr-plant.txt (backend, in worktree glossplant), gr-plantfe.txt (frontend). Leading space in a lexeme form: FwData word search differs (exists for words too, not ours).
Left: push, CI dispatch, PR record, Devin, merge trial into everything, remove worktrees, stop vite (/tmp/run/gr-vite.pid)
## DONE 247dc3cc5 pushed, CI 52483402477 green, Devin nothing new, PR record updated.
## Merge into claude/everything (tried on 9d70d9e0b, which contains fdcafb0aa). Local branch glossmerge-trial = 1516bf582, worktree /home/user/wt/glossmerge
Conflicts (12 files), all "keep both": LcmCrdt/Data/EntryQueryHelpers.cs, LcmCrdt/Json.cs (git shares the body lines: HasPlainText needs its own throw body), getting-started.md (gloss text before "## Comment on a word"), in-memory-demo-api.ts, 8 .po (then pnpm i18n:extract).
Not conflicts, but needed:
1 SenseRowFilterMapProvider: add EntrySensesSemanticDomainsId and EntrySensesExampleSentencesSentenceTranslation (build error without) and EntrySensesPartOfSpeechIdConverter (NO build error: part of speech filter then finds nothing in CRDT; tests catch it).
2 tasks-service.ts: TASK_SORT = {...} as const satisfies SortConfig (svelte-check error in round-total.ts).
Then: GlossRowComparison 1/1, LcmCrdt GlossRow 13/13, svelte-check 0, Playwright gloss-sort + list-state 49/49. Not run there: FwData gloss tests, rest of the suites.
Worth doing on merge, not done: EntryRow's gloss branch lacks what everything added to the other rows: lang/data-ws on texts, VariantBadge and "Variant of ..." (a variant without a meaning shows "No gloss"), showsField + getCurrentLabel for the part of speech.
