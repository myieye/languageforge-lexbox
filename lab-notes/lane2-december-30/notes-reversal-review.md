# Review of fork PR 310 (reversal screen), started 21:00
## My list, from the title and base code only
1. No index at all / index but no entries: menu item shown? dead screen? empty text.
2. Entry whose senses are all deleted; sense deleted but parent entry alive; sense whose ENTRY is deleted; parent deleted (child becomes top level); parent in other index; loop of parents (base's tree walk drops loops completely); very deep nesting.
3. 20,000 rows: paging vs all; DOM size; memory; json size; time per key; two calls per key.
4. Search: accents, case, NFC/NFD, other writing systems of the form, matching sub entries keep parent; wildcards % _ ; empty/space only; regex chars; sort order by ws collation; missing form in index ws -> blank row.
5. Right-to-left texts and mixed; dir=auto; fonts per ws.
6. Late answers overwrite newer; error then stuck spinner; dispose; index switched mid-load.
7. Sync while open: list jumps, scroll lost, duplicates between pages, stale.
8. Phone: Back from opened word goes to list with search/scroll kept; Back on dialog.
9. Keyboard: list roles, focus, enter; names for search and select; heading.
10. Custom views hiding fields; roles (observer); FwData where writes unsupported; old features flag.
11. FwData direct: ws codes, thread, empty forms, `***` texts, index with ws not in project, sort ICU; LCM cache reads on another thread; duplicate index for the same ws.
12. Strings not in i18n; plural; locale files.
13. API: IMiniLcmReadApi new methods: implementations elsewhere (sync wrapper, FwHeadless, MiniLcm web routes, normalization, validation, extensibility), breaking JS interface / audits for clients.
14. Stored data: verify files untouched.

## Result (21:27)
- I found no product fault; Devin (de5c34689) found 2, both fixed with failing tests first: 334837813 (reversal entries by local/folder sync now publish EntriesChanged, sidebar refetches on it; solves open point 1) and 92172652a (surrogate pairs, word start). Not reviewed again by Devin.
- Final CI dispatched for 10409a453 (a type fix for the tests after 334837813), not read; earlier runs of today cancelled as superseded.
- Planted 7 bugs (rr/plant.py in the scratchpad): NONE noticed by the tests of 5985eee89: audio file name as text; letter after an accent = word start; loop of parents hides entries; ctrl+click opens in place; new search stays scrolled down; open word stays in another language; older search wins when its rows (not ids) come late. All caught now.
- Flaky test fixed: "a sync refreshes the rows" picked a row before the list had scrolled (3 of 4 full local runs failed).
- Loops of parents can't be stored (WouldMakeReversalLoop), so that is a test of ReversalIndexReader alone.
- Real app (rr/desk.mjs, cr.mjs, fwe.mjs, phone.mjs): sena-3 public sample + 19,389 en / 1,419 pt entries (rr/addrev.py writes them into the fwdata file), opened directly; CRDT copy with 20,204. Search, typing, accents, Arabic, open/edit/delete a word, both kinds. Phone width: Back + focus on the FieldWorks project; only list and scrolling on the CRDT one. No console errors but one 404 at load, also on the home page.
- Open points judged: (1) local/folder sync: fixed, see above. (2) search 0.26 to 0.58 s incl. 0.15 s debounce, debug build; the 0.8 s was the busy machine. Fine. (3) "Meaning index" fits Lite's "Meaning"; a person decides.
- CI at 5985eee89: run 52612591991 green (1 flaky: long-select on webkit, not this branch's). Watch the Ctrl+click test in webkit/firefox there.
- Devin at de5c34689: done, see above.
- Not tested: slow phone (each search loads all forms; older ones aren't cancelled), real phone, screen reader, a real sync with Lexbox while the list is open, custom views and roles in the real app.
