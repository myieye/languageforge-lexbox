# Notes: adding words

Worktree /home/user/wt/addwords, branch claude/lab-add-words-on-everything (from claude/everything a14034dd9).

## Steps 1 to 4 against claude/everything a14034dd9: all four are still missing
1. `Entry.Headword()` still takes the first form by code, recordings included. `LcmHelpers.BestVernacularAlternative` is the FieldWorks twin.
2. `viewFirstDefOrGlossIn` leaves recordings out for the view, but its fallback uses `this.analysis`, which has them.
3. `SubjectPopup` shows `DictionaryEntry` only: no player, no photo.
4. `EntryRow` (twice) says "Untitled". `DictionaryEntry` shows nothing.
Already there: domain search and tree (#174, #261), unsaved recordings (#240), pictures (#238), audio in fields (#251), turning on audio (#254), possible duplicates (#280).

## The shortest flow, one page, "Add words"
The rule for everything: there is one word on the card. A sound, a photo or a text goes to that word while it has none, and otherwise starts a new word. So nobody has to say "new word" or "same word".

(a) Can't read, phone, offline
1. Side bar item with a microphone. The page opens with a big red microphone and a camera beside it.
2. Press the microphone: it turns into a stop square, and a ring moves with the voice. Say the word. Press again.
3. The word is on the card at once and plays itself back. That is the confirmation; no text is needed.
4. Press the microphone again for the next word: 2 taps a word. Or press the camera first: the photo shows on the card and the microphone pulses, "now say it".
5. Wrong? The bin on the card. An arrow puts it back.
No internet changes nothing on the screen, as the project is on the device.

(b) Fast typist, computer
Type the word, Enter, type the meaning, Enter. The cursor is back in the first field. No mouse.
A phone shows the same two fields after pressing the keyboard button.

## Dropped for simplicity
- Questions about duplicates that stop anybody. Same word and same meaning: not added, a note says so. Same word, other meaning: saved; "Possible duplicates" (#280) is the place to join them.
- "Similar word" notes, spoken meanings, "ask me step by step", counters like "3 of 12 topics", permission explanations, "say the word for the picture" cards.
- Long and deep topics as pictures. Only the 2 top levels (about 70) have a picture; finer ones are found by typing.
- Sound for topics: text to speech is missing in Android's web view, and recordings would need somebody to speak them in each language. For Tim.
- Confirmation windows. Only undo.

## Topics
- No topic is the start, so nobody has to choose or skip.
- A picture tile at the top opens 9 big pictures (sky, person, speech, family, house, work, movement, size, grammar), then the pictures one level below. Pressing one closes the list and shows it at the top. A cross takes it off, an arrow goes to the next picture.
- People who read see the name below each picture, a search box, and SIL's English questions if the project uses English.

## What could break
1. A press on the microphone while the last recording is still being converted: the queue must keep both.
2. Two fast presses must not make two recordings or an empty word.
3. Phone call, other app, page hidden or left while recording: stop and keep.
4. App killed while recording: pieces are stored each second, and become a word at the next start.
5. App killed between saving the file and creating the word: the same ids are used again, so no second word.
6. createEntry fails, a meaning arrives meanwhile, "Try again" must save both. So the word is kept as a whole, not as steps.
7. Answer lost although it was saved: look before creating again.
8. Somebody deletes the word meanwhile: don't bring it back.
9. The wrong word gets the photo: visible on the card, and undone there.
10. Affixes: "-angaza" + Enter must become a suffix although the check waits for a pause.
11. Project without audio language, no microphone, permission refused, read-only role, FieldWorks project opened directly.
12. Storage full or IndexedDB blocked: must still save directly.
13. Pending words of one project must not turn up in another one.
14. Playing back must not be recorded into the next word: stop it when the microphone starts.
15. FwLiteWeb may use another port at the next start, so the browser storage is another one.

Covering all texts: step 1 microphone, camera and stop square are clear; step 3 is clear through the sound; "not saved" needs a red mark plus a round arrow. Weak: finding the page the first time (a side bar behind a menu), and the topic pictures for "states" and "grammar".

## State
- Step 1: #305, claude/recorded-word-names cf4f79074, on claude/links-dynamic (the name is stored on apply; that branch rebuilds snapshots anyway). 3 + 2 .NET tests ran.
- Step 2: #306, claude/recorded-meaning-no-address 72f3bb645, on claude/accessible-page.
- Coordinator: no more separate small pull requests. Steps 3 and 4 are commits in the page's branch.
- Steps 3, 4 and the page: #307, claude/lab-add-words-on-everything d850312df, on claude/everything. Based on it because it needs #174, #238, #265, #254 (with #251, #197), #280, #162, #184, #305, #306.
- Files: frontend/viewer/src/project/add-words/. `added-words.svelte.ts` is the queue (a word is kept whole, not as steps), `word-store.ts` IndexedDB, `voice-recorder.svelte.ts`.
- Own small recorder on purpose: the shared one asks for the microphone when it opens and can't hand over pieces. FLAC conversion, photo types, file names, duplicate check and topic search are reused.
- A window holds a Web Lock, so that a second window doesn't take its unfinished words.
- Dev server: port 5391, config /tmp/run/keep/aw-local.config.ts (copy to tests/ui/, never commit). Pictures: /tmp/run/keep/aw-look.mjs.

## Ran
Unit: whole viewer suite 1605 before the last test-only commit. svelte-check and eslint clean. Playwright, Chromium only: add-words 9, words-without-text 1. .NET: 3 + 2 for step 1, on its own branch, not after the merge into #307.

## Open, in this order
1. Real backend and FieldWorks sync: a word with only a recording and only a photo, in the list and in the .fwdata, twice.
2. CI result on the branch; other viewer tests that name "Untitled" or count side bar items may need a look. WebKit may lack MediaRecorder.
3. Independent reader for "never lost". Known: FwLiteWeb binds port 0, so the browser storage is a new one at each start and unsaved words of a killed app are not found again there. MAUI has a fixed origin (not checked).
4. A FieldWorks project opened directly: not tried.
5. SIL's English questions for readers: not built. #212 has the data file. Decide whether they are worth the space.
6. A first way in for people who can't read: the page is behind the side bar menu on a phone.
7. The demo has only two made-up topics ("Fruit" gets the picture of 1, the earth).
8. A failed deletion shows the word again with a red mark; "try again" there saves it rather than deletes it.
9. Two topics pictures in a row: the arrow skips the 9 top pictures and goes through the level below.
- PAUSED on request (quota). Everything is pushed: #307 at d850312df, #305 cf4f79074, #306 72f3bb645. Next step: read the CI run of the branch, then point 1 above.

## From the coordinator, 16:58 UTC
CI run 52555115178 of #307: only WebKit failed, twice each: add-words.test.ts:51, :63, :86, :94 (phone). Clicks time out, and one "toBeInViewport" fails. Treat it as a real fault on iPhones until shown otherwise. Log: /tmp/run/j162607386384.log

## Review and finish (second helper), 21:30 UTC
- Head 025d501a7 on #307, ac25e7120 on #306, #305 unchanged. claude/everything 3d0805720 is merged in.
- WebKit: Playwright's WebKit on Linux has no MediaRecorder and its microphone mock fails too. The tests bring a small recorder of their own when there is none. To try that in Chromium: delete window.MediaRecorder at the top of the init script.
- Fixed: words left when a project closed were not taken up again in the same window (the lock was never released); a later photo put old text back over a correction made elsewhere; a failed conversion blocked the word for good (now saved as recorded); leaving between word and meaning doubled the word; an emptied field overwrote the last word; hanging search on a lost connection; playing after leaving or into a call; the bin during a recording; languages not loaded yet at the start; affixes on a word with a photo.
- Real app: seed and sync come from claude/lab-tryout (Tryout, needs Templates from the sil.lcmodel package). Scripts were in the scratchpad: real.mjs, kill.mjs (kills app and browser), r2.mjs (closing a project).
- Decisions: hold to talk works beside press twice. While recording everything but the stop button is inert. Meanings are compared exactly, case aside, in the first analysis language.
- Open: a planted bug "the last word plays into the next recording" is not caught; "full device" of IndexedDB itself has no test; real phones; FW Lite Web's changing port; a first way in for people who can't read.
