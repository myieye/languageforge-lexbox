# Adding words: design first (started Dec 31, 23:05 UTC)

## 1. Written before reading the code (only descriptions and tracker read)

What the page promises:
- P1 What was said, photographed or entered gets into the dictionary once, whatever happens to window, app or connection.
- P2 Half-typed text is there again after a reload, in its own window, under its own meaning.
- P3 Parts of one word (sound, photo, text, meaning, topic, line of the list) stay together.
- P4 Removed stays removed; the round arrow brings all of it back.
- P5 A word that is there already isn't added twice without a word about it.
- P6 What somebody else changed is never replaced.
- P7 Nothing of one person is shown to or saved by another person on the device.
- P8 What can't be kept or saved is told.
- P9 What isn't saved goes with a deleted project.

Smallest state: ONE kind of record per word, in IndexedDB.
  key: user + project + word id. id is made on the device at the first keystroke, sound or photo.
  fields: owner (session, alive while its lock is held); wanted {text, meaning, sound, photo, topic, line};
          had (what the dictionary last answered it holds, or nothing); checked (asked for duplicates); gone (yes/no: the person wants it away).
  Half-typed text is a field of the record of the card (typing, not yet entered), not a store of its own.
When: written before the screen says it is there, and before each request.
Who: the window that holds the owner's lock. Taking over = one transaction which replaces the owner if its lock is free.
One rule for deleting a record: only when the dictionary has answered that it holds `wanted` (or, with `gone`, that it doesn't hold the word),
or the person threw it away before anything was sent. Everything else (failed, refused, known already, closed) keeps the record.
One step for everything, `settle(record)`: read the word, compare with had/wanted, send the difference, repeat. Reload, take-over, retry, undo are all "settle again".
States: record absent / to settle / to remove. On the screen: also waiting, failed.

## 2. Runs (Dec 31)
- Random test: 12,000 new seeds from 300001 and 300 from 200001, no loss (before my changes).
- Browser histories: 30 new seeds from 40100, one real red (40115), an error of the check: a photo was added to a word that carries somebody else's note, then the bin; the word stays, rightly. Check corrected. Three others were red because I edited files under the running server; green again.
- History 22: a word is taken off with the bin before its meaning is typed, text still in the field, Enter in the word field did nothing. Nothing is lost (the text stays in the field and is there after a reload), but Enter should add it again, as Enter in the meaning does. Product fixed; also saves the special case in enterGloss. Test failed before.
- Read: 4da0190c2 = 0616b1aaa, a3075ceff = 1e0bdf90c, 17ce3050e.
- While reading: with somebody else signed in on the open page, retryAll saved the failed words of the person before. Fixed (#374, #355), test failed before.
- Then found by the comparison below: a typed word was only in localStorage until the dictionary had answered. Chromium writes localStorage down up to about 5 s later. Measured with a killed browser (own small page, 4 tries each): localStorage kept 0/4 after 0, 50, 200, 1000 ms, 4/4 after 6 s; IndexedDB 4/4 always. In the page with a search that doesn't answer, killed 0.5 s after Enter: before 0/4 kept, after the change 4/4.
- After the changes: see "Runs at the end".

## 3. Comparison
The code has my record nearly as designed: one per word, in IndexedDB, ids made here, owner = lock, removed only when the project has it. `sent` is needed in addition to `had` (an answer can get lost): my design had forgotten it. #399 is the rule for other people's changes; nothing to add.
Three differences:
a) The word in the field exists twice: as the record, and as a copy in the stored draft (`added`, ids and texts), in another store with another durability. `resume`, `#askIfSaved`, `complete`, `existing = []` and most of TypedWord's care exist only to bring the two together again.
b) `complete`: whether the record is stored depended on where the text was. Only some steps knew that (store, slip of the finger, undo, emptied field). REMOVED as a storage rule tonight: what was entered is always stored. It only decides now when something is told.
c) A saved photo stays stored for its line. That is a feature, not a repair: about 25 lines (isOnlyPhoto, #goOnWithPhoto, #dropIfAnswered, #forgetSaved), and it needed 2 fixes on the day it was built.

Faults of the past rounds (37 counted from the commits and the pull requests; only state handling, list parsing and labels left out):
- 17 impossible with one record per word that is stored from the first letter (10 of them come from a). Examples: late answer took the wrong word; second photo shown, never saved; text back without its photo; emptied field; shared draft; draft emptied before the word was stored; two windows took one word (0616b1aaa); meaning went to a colleague's word; the kill found tonight would be the 18th.
- 2 ended by #399 already.
- 18 not: proxies and Safari's files, the photo that is made smaller, focus, a word typed again while it is being deleted, full device, lost answers (`sent`), somebody else signing in on the open page, the photo that waits for its line (2).
What is asked for and what isn't:
- Photo first, word later: asked for ("taking a photo results in an entry"). The second visit (c) nobody asked for by name, it came from our own tests; without it a line gets two entries. Keep: cheap, and dropping it makes work for a person.
- A second photo costs nothing: "starts a new word" is the general rule.
- Taking over from a closed window: needed for reload and kill anyway (a reload IS a closed window). Only waiting for a window that is still open is extra: 4 lines and the focus listener. Keep.
- The card goes back to the word before (`before`, about 6 lines): nobody asked, tests ask for it. Not worth touching.

## 4. Verdict
The core is right. Put the half-typed text into the record (a), but not tonight. It would take: a table for files apart from the texts (or each letter rewrites a photo of up to 5 MB), the draft per line of a list as a record in the state "typing", readDraft no longer synchronous (TypedWord shows it at once today), and 9 unit tests that begin with `resume(copy from the field)`. Removes about 165 lines (word-draft 80, resume 19, #askIfSaved 18, whenEnded 5, TypedWord about 45) and adds about 70; per word 12 flags become about 9. One to two days with its random tests. Could break: a letter typed right before a reload (IndexedDB is asynchronous, localStorage is not, within one browser), and drafts that testers have now. Worth it if this page gets one more fault of kind (a), otherwise not.

## 5. Built (branches of the pull requests, see heads below)
1. TypedWord: Enter adds a removed word again (history 22). #373/#316.
2. `complete` no longer decides whether something is stored (3 conditions gone, no new state). #373/#316. Also: the question before a project is deleted counts such a word now.
3. New fault found by the random test once it typed words without a meaning (history 707123): a recording that is going on was only in the variable of beginRecording. Saving or forgetting its word took the pieces off the device until the next second. AddedWord.said, read by #store and #forget. #373/#316.
4. retryAll leaves words of somebody else. #374/#355.
5. Checks: histories 40115 (note), entered words must be stored at once also while stalled (stricter than before), new step in the visits test.
All old tests pass; none was changed except the browser histories' check of notes (it demanded a wrong result) and the stricter one.
## 6. Open
- Half-typed text (no Enter) typed in the last seconds before the app is KILLED is lost: localStorage. Reload and closed windows keep it. Same limit wherever else the app relies on localStorage for a killed app (drafts, unsaved edits): worth one look by the coordinator.
- With somebody else signed in on the open page, the list still shows the words of the person before, and the field their half-typed text.
- Photos that wait for a line are read whole from the database at each focus of the window: 10 of 3 MB 0.07 s, 100 of them 0.9 s on this machine. Fine for tens. An index on the session would end it.
- WebKit not run. No .NET, no real app.

## Heads (Jan 1, 00:02 UTC): #373 aba613342, #374 2041172be, #375 436a8ddce, #316 734c86bee, #355 188127f46, #349 3061d652f, lab 496012377. Records of these and #343 updated. CI not started.
Runs at the end: lab 196 unit tests, 76 Playwright tests (page, windows, list, forget-unsaved), histories 70500-70529 (final code), 60300-60329 and 1-22 (before the recording fix), all green. Visits: 16,000 seeds (700001-, 900001-) on #375 with the final code. Unit tests and svelte-check on all six branches.
Red on the way: add-words-windows:38 once by its 30 s limit at load 11, green in the full rerun; the histories test of #373 once while I switched the branch under it, 3 of 3 green alone.
