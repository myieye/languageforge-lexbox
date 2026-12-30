# Review of #349 (word list) - own risk list, written before tests/description/author's notes
1. Half-typed text (draft) carries no meaning: hidden keyboard + Next, second window moving the shared place, reload -> lands under another meaning.
2. Photo is prepared/taken asynchronously: Next meanwhile -> photo under the next meaning.
3. Start with a slow dictionary, dialog dismissed: screen shows new list, words.prompt still old/none.
4. Recording/typing before the stored list is loaded -> prompt changes under it.
5. Two windows: place overwritten by the other list; parts of the other list leak; FieldWorks project and its copy share the code.
6. Only upper/lower case differs (Arm/arm, Turkey/turkey): dropped from the list or passed over unseen.
7. Meaning with a photo only counts as "has a word" and is passed over.
8. Reading the dictionary fails once: never read again until the page reopens.
9. Delete of old parts fails -> old list with new header in memory.
10. Late answer of a duplicate search under next prompt; same prompt again (new object).
11. Files: BOM, UTF-16 w/o BOM, cp1252, quotes, header lines, xls/pdf/rtf, 10k lines, long line.
12. Event subscription inside getOrAdd dies with the first page.
13. Read-only/commenter; 320 px; keyboard; long language.
14. Plugin removed from gallery: features lost.

# Result (head 61efeae8c)
Planted before reading tests: 7. Caught 3 (late word, place id, removed word). Survived 4: next() before reading (equivalent), waiting for the old read (redundant, line removed), language of the open word (test added), current word not cleared (guarded elsewhere; only the card in Playwright shows it).
Confirmed by trying, then fixed:
- text typed, keyboard hidden, arrow -> saved under next meaning
- draft shared by all windows AND read from storage at Enter (runed PersistedState) -> other window's text saved / own text lost; also applied without a list. Drafts are now in memory per window, stored per meaning.
- photo still being resized + arrow -> next meaning
- dialog dismissed during slow start -> recording without meaning
- word typed without a list, slow search, list opened -> got the list's meaning
- Arm/arm dropped; photo-only counted as answered; failed read never repeated; two windows' places; list shared by FieldWorks project and its copy; focus lost after Start; long button at 320 px
Devin (on da9fe9c55, launched 1 s after the push, its view was older): finished promise left in #reading (I had missed it), free-form words not counted, CSV separator inside quotes. Rejected: single-column heading "English" is dropped (author's test wants it).
LESSON: check that .head from Devin's info is the new commit BEFORE maybe-launch; it silently reviews the older one. No second review started (one was allowed).
Files tried: UTF-16 without BOM -> error text; RTF -> gibberish visible in the box; 10,000 lines: 0.8 s to read, 0.8 s to start, reload under 2 s (demo).
Left: "Turkey" in the dictionary still passes over "turkey" when only one is in the list (else lists with capitals would pass over nothing). Two homonymous meanings in a list are one. Text left in a shared non-list draft: last window wins on restart. Wrong legacy encodings (not Windows-1252) show as gibberish; docs say to paste.
Not run: WebKit, .NET app after the fixes, phone, screen reader, real second window (imitated through storage).
