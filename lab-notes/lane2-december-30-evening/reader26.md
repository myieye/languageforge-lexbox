# reader26
Merge of #349 into the batch: conflicts trivial (comment case; test label), #349's side, nothing of ea74f1ace lost. svelte-check 0 errors, 100 unit tests green.
## Risk list (before reading tests)
1. Answer arrives while the file chooser is open, big photo still being prepared: #ask waited only for the older capture -> word dropped, photo to the word before. SUSPECT
2. Reopened app: word had a photo already, second photo has the same pictureId -> silently not saved. SUSPECT
3. Field emptied while unconfirmed: word neither stored nor in the draft, app closes -> lost. SUSPECT
4. File chooser open when the page is left: capture never ends -> later known words "saving" for ever, lock kept.
5. Photo/recording on a word that exists: silent duplicate. Also photo first then text, and saved text corrected to an existing one.
6. Drop puts current back to the wrong word. 7. Answer for an old text. 8. Short recording forgets a complete word. 9. Same word twice. 10. topic proxy not storable. 11. two windows adopt the same word. 12. remove/putBack while unconfirmed. 13. prompt changes while photo is prepared.
Pushed the merge: b61387e11 on claude/lab-batch26-lane2; 40 Playwright tests add-words*, 100 unit.
Confirmed faults: 1 and 2 (failing tests first), fixing on #316 (worktree reader26-316). Rule for existing word + photo: keep both, say so ("This one was added too.").
Heads: #316 4eeb23913, #355 069fa56df, #349 0f6682185, #373 74b9d6b9e, #374 b9b96667e, #375 82e7ba9c7, batch a6b036da8. PR texts updated.
Planted: 12 (8 caught, 4 after new unit tests: word before comes back after "done", same text while the first is saved, twice before an answer, photo still on the device after restart). Histories: 40 fresh seeds green, but never typed a word twice; now every 4th does; both planted bugs there caught.
App by hand (batch, real backend, SIGSTOP as a stalled backend): add words, photo/recording, reopen + second photo (2 pictures in the db), default view card, saving while stalled then next word, comment, review list, mark while stalled, changed since. No fault. Log line "Mapper has switched to slow mode" from ListActivityAuthors, harmless.
Open: app closed before the answer -> next start adds without asking, silently twice.
Word list on a phone size with a stalled backend and a second window in the real app: Mond/moon with photo, Sonne/sun, both right.
