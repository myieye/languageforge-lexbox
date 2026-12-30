# Reversal index screen (branch claude/reversal-3-screen, on claude/reversal-2-sync, worktree /home/user/wt/reversal)
Checked Dec 29 20:23 UTC: no open PR or branch on the fork has this screen.

## Design (ux-expert, decided)
Own sidebar item after Browse: "Reversal index" (Classic) / "Meaning index" (Lite), only when an index has entries.
Master/detail: list left, the normal EntryView right (phone: full screen). Rows: form, one link per word (headword + gloss), subentries nested.
Language menu (only with 2+), search in reversal forms only. URL holds ws, q, open word. No arrow-key grid: list + links.

## API (read only, no stored type/change type/migration)
GetReversalIndexes(), FindReversalEntries(ws, query, matchDiacritics) -> ordered ids of top-level entries, GetReversalIndexRows(ws, ids) -> trees with words.
Sort, search and tree logic is one shared class in MiniLcm, so both implementations agree and the storage can change underneath.

## Risks written before coding
| Risk | Cover |
|---|---|
| Two implementations sort/search differently | shared code + conformance tests |
| Collation of an index whose writing system isn't in the project | test (falls back) |
| 20,000 entries slow, per scrolled page | ids once, rows by id; measured, see below |
| Pages overlap or skip when data changes while scrolling | ids are fixed per result; deleted ids are skipped; test |
| Subentry separated from parent, or lost | rows are whole trees; tests, 3 levels |
| Parent in another index / deleted parent hides an entry | conformance/CRDT test: shows top-level |
| Entry without meaning / form is confusing | wording + Playwright |
| Deleted sense or entry still linked | tests |
| Project without reversal entries sees something new | Playwright + API test (empty index in FieldWorks) |
| Damaged FieldWorks index breaks the screen | test |
| NFC typed text doesn't find NFD data | normalization test + conformance |
| Rows go stale after sync (no event for reversal-only change) | viewer refreshes on sync; test |
| Late answer of an old search wins | loader unit test |
| Phone Back loses place | Playwright |
| Unsaved edits in EntryView when choosing another word | same EntryView/MasterDetail as Browse; reason |
| RTL | dir=auto per text; Playwright |
| Screen reader / keyboard | roles, setsize/posinset; Playwright. Real screen reader: not tested |

## Measured (20,000 entries, 4,000 of them subentries, shared cloud machine, CRDT, in process)
Indexes 6 ms (first 51), whole ordered list 0.10 to 0.18 s (first 0.30), search 0.08 to 0.24 s, 50 rows 13 to 17 ms (first 113).

## Log
- Step 1 API: done, 18 CRDT + 33 FwData (with the older reversal tests) + normalization tests pass.
- Step 2 screen, docs, i18n: pushed. Next: try with the real backend (TmpTryReversal.cs in FwLiteProjectSync.Tests is a throwaway, never commit), review own diff, planted bugs, draft PR, start CI.
- Tried with the real FwLiteWeb and a synced CRDT project of 20,204 entries: fine. 8 planted bugs noticed. All 768 viewer unit tests, svelte-check, eslint, docs build pass locally.
- Found by tests while building: refresh jumped the list to the top (fixed).
- Draft PR opened at 5985eee89, Fork FwLite started by hand.
## Next steps
1. Read the CI run; fix what it finds. 2. One Devin review or /code-review. 3. Merge into claude/everything (both ReversalEntry sides: only CrdtReversalEntryApi queries depend on storage). 4. If the stored format changes: rewrite GetReversalIndexes/FindReversalEntries/GetReversalIndexRows in CrdtReversalEntryApi, conformance tests stay.
5. Ask about the name "Meaning index". 6. Local (non-Lexbox) sync doesn't refresh an open list for reversal-only changes.
Not tested: real project, FwData project in the app, phone, screen reader, Safari.
