# Second reading of #349: unsaved work and meanings (heads 1825dd549 on #349, ae11d90b1 on #355)

## Rules now
- Unsaved word/sound/photo: IndexedDB, owned by a session = Web Lock of one window (or one opening of a project). Owner writes; others only after the lock is free. Deleted when saved.
- Half-typed text: localStorage `add-words-draft:<session>:<projectType>:<code>[:<ws>:<meaning>]`. SAME rule (word-draft.ts). Before: one shared key, read again at every Enter (runed PersistedState, `current` reads storage even with syncTabs false).
- List: preferences, per project and type on the device; read once per page opening. Place: per list id, last window wins.
- Which meaning: whatever was on the screen when the answer began (text: `about`, sound: beginRecording, photo: now passed along). AddedWords.#target is the one place that decides.
Was anything unnecessary? The separate storage name and format for list drafts: gone. Meaning in the draft's key is needed only because another window moves the place.

## What #316 lost with two windows (tried with two real pages)
A saves "kali" (meaning missing), B half-types "mwezi", A types meaning + Enter => A's saved word becomes "mwezi"/"fierce", kali is gone, B's Enter does nothing. Not entered yet: A's text lost, B's saved in its place. New window starts with the other's text.

## Fixed, each with a test seen failing
#355: shared draft; word left by a window that opened later (only looked for at the start; now also on focus); draft emptied before the word was in IndexedDB.
#349: photo after the arrow, between camera button and result (unit test only; captureImage not tried).

## Random histories (tests/ui/add-words-histories.test.ts)
HISTORIES=n FIRST_HISTORY=seed SHOW_HISTORIES=1. Dictionary lives in the test, so a reload keeps it; both pages hear changes. About 10 s each on the loaded machine.
Default 8 find: old drafts of 61efeae8c (3 of 8), arrow doesn't enter (4), late text gets the current meaning (1). Don't find: taking the draft of a live window (add-words-windows.test.ts does).
Choice of steps is seeded, timing isn't. 60 passed in an earlier form (before the start was changed and a second window made likelier).
TRAPS: restart vite after swapping sources with git checkout, it served stale modules (false results). `playwright test word-list` matches the worktree's path, i.e. all 947 tests: use `ui/word-list`.

## Known limits
- Several windows closed with text for one meaning: one is shown, the others at later visits. A reloaded window can get the other's text first.
- No Web Locks (http on another address): a new window takes text of an open one.
- Loading a list in the milliseconds in which another window replaces it could give a short list. Read in the code, not tried.
- Page left within 0.3 s of Enter on a word, back, then the meaning: may make a second word. Read in the code, not tried; older than #349.

## Not run
WebKit locally (run 52712094735 does), phone, native camera, FieldWorks sync. Launcher test fails locally: needs a published binary.

# WebKit, December 30, after run 52712094735 was red (heads: #355 aa2a89b5b, #349 bdb1c6b15, batch 25 d40a82c42)
Trace of history 7: "UnknownError: Error preparing Blob/File data to be stored in object store" at every put with a recording, then the reload.
Probe with real WebKit 2405: private (ephemeral) context refuses Blob and File, keeps ArrayBuffer; persistent profile keeps all three, also through a restart. So a person loses it in a private window of Safari, not in a normal one. Not tried: a real iPhone, the MAUI web view (normally persistent).
- LOSS, history 7 (traced): an unsaved sound (or photo, or text typed onto such a word) gone after reload/close. No list needed, so fixed in #355: word-store.ts stores bytes, one write after the other; test in add-words-windows (stub in Chromium, native in WebKit), red before in both. Histories 2 and 8: the same error in the trace of 8; 2 has text on a photo's word.
- TEST, add-words-windows:60: find() ran in the page that was reloading. Waits for `load` now. The text itself survives.
- TEST, histories (seen after the fix): reload within ms of an answer; the last answer checked before it was stored. Now wait until it is stored (max 3 s; measured 7 to 280 ms), then close. With the old word-store and this wait, 3 of 8 still fail in WebKit, so it isn't looser.
Limit: a photo or sound is lost if the window dies within that quarter of a second. Text isn't.
WebKit runs here: PLAYWRIGHT_BROWSERS_PATH=$S/pwb (install webkit, then install-deps webkit, both worked).
Worktrees left: /home/user/wt/word-list, add-words-two-windows, batch25.
