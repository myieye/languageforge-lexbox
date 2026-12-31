# reader-open-word (started Dec 31, 07:52 UTC)
## Own list, before the author's notes
1. Own second save slips in between refusal and retry (then own older text beats own newer). 2. Two quick saves in one field: second note hides first / next key clears it. 3. A remote clock ahead: the save "wins" but the other text stays. 4. Same field in two places (dialog, two translations). 5. Deleted part with somebody else's new part in it, moved parts. 6. NFC/NFD. 7. Restore/undo merge: `before` is what was on screen. 8. Lost connection/closed page: nobody told (known). 9. Callers without a start. 10. Frontend list of texts and backend list drift apart. 11. FwData check and write not in one step. 12. Text cleared by the other.
## Found so far (08:28 UTC)
- FAULT 1 (#185, fixed d8e0336ed): the note went with the next letter, in the instant it appeared, when typing went on after Enter or a hidden window. Now it stays 5 s.
- FAULT 2 (only where custom fields are, so the combined branch): a custom field with one text has it in any language; a text typed in another language wiped theirs, no refusal, no note. CRDT and FieldWorks. Fixed in ReplacedValues (singleTexts) and replaced-texts.ts (isSingle).
- Real app, two windows, pages closing/reloading: 11 CRDT + 4 FieldWorks (Chromium) + 3 CRDT (WebKit) histories: nothing unexplained apart from the known gap. Message taken out: 8 found in 3 histories.
- lab branch had #185 as a patch, not a merge: recorded with -s ours at 87a27faa6, then merged for real.
## End
- Heads: #399 54d62d14d, #167 80eb8f81b, #185 d27cca230, #390 400784583, #400 a97e3cb5b, #186 b3d3cf58b (its SaveIfUnchangedTests didn't build before), #354 095fdeb83, base of #365 e72fafb61, #365 8b80e4d0f, #373 79d20d9f2, #374 2989a0c09, #375 a970657ea, lab claude/lab-reader-open-word ca354bc49. Records of all of them updated.
- The single-text fix (ca354bc49) is on the lab branch only: #399 has no custom fields. It has to go into claude/everything with it.
- Design: keep. One way to save (UpdateEntry with what it may replace) plus a loop; the viewer needs one call because a closing page can't answer.
- Known gap left: also when the page goes within about a second after leaving the field. An answer kept in memory dies with the desktop app; stored, it needs a place, a user and a mark of who has seen it.
- Plants: 11. Found by the author's tests 7. Tests added for 3 (seen part, language of the note, custom field of an example). Left: a word being left (inert), covered by the 5 second message. A 12th, before := what was seen, is found only by the new histories.
- Scripts: /tmp/run/ro/scripts/pages.mjs (two windows at random), single.mjs.
- Read only: plugins and the local web API (they pass null, replace without a word, as #399 says). FieldWorks "Restore" from the screen.
- CI: 52926499753 (lab, d8caf3615): all green but WebKit 7/8, cut off at 40 min while still green, 43 of 184 tests done. 52926502461 (#185, 87a27faa6): .NET and unit tests green, UI cut off at 30 min; only the known entries-list:441 (WebKit) red. New: 52936304851 (lab), 52936307871 (#185), unread.
- Not rerun after the lab's last commit: all else than the parts named. 
