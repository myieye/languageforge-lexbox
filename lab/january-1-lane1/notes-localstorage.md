# What the viewer keeps in the browser's storage, and what a kill takes (Jan 1, 2027)

Branch: claude/lab-durable-drafts (from 3ef316763). No pull request, no CI yet: an independent reader first.

## 1. Two corrections to the question
- Drafts (#167) and waiting edits (#133, #185, #251, #399) are NOT in localStorage but in sessionStorage. A killed or closed app loses all of them, however old, not just the last seconds.
- localStorage is not "up to 5 s late". Chromium writes the first change after 5 s and then about once a minute (it seems to allow 60 writes an hour).
  Measured, own small page, killed with SIGKILL, one run each (last value written -> value found):
  | written at | killed | localStorage | sessionStorage | IndexedDB strict |
  |---|---|---|---|---|
  | 0 s | 7 s later | kept | nothing | kept |
  | 0 and 10 s | 7 s later | the one of 0 s | nothing | kept |
  | 0 and 10 s | 30 s later | the one of 0 s | nothing | kept |
  | 0 and 10 s | 55 s later | kept | nothing | kept |
  | 0 and 10 s, other tab in front | 7 s later | the one of 0 s | nothing | kept |
  | every 0.2 s for 110 s | 7 s later | number 295 of 540, about 50 s old | nothing | 540 |
  | 0 and 10 s, then the only page closed | 1 s later | kept | nothing | kept |
  The earlier measurement used one write in a fresh profile, so it saw only the first 5 s.

## 2. Table of uses
| What | Where | Written / read | Belongs to | Lost in a kill | Worth a cure |
|---|---|---|---|---|---|
| Drafts: new word, meaning, example, variant form, caption, sent picture, skipped task text | sessionStorage draft-* | when the dialog closes, or the page is hidden, reloaded or closed / when the dialog opens | project, user in the key, window | everything | YES, built |
| Comment drafts | the same | each letter | the same | everything | YES, built |
| Waiting edits | sessionStorage unsaved-* | at each save, removed by the answer / once when the project opens | project, user in the row, window | edits without an answer | no |
| Half-typed word and meaning | localStorage add-words-draft:* | each letter / when the page opens | session, project, user | up to a minute of typing in one field; an older text can stand there again | no, known limit |
| Entered words, recordings | IndexedDB | at once | user, project, session | nothing | done before |
| deleting-project:* | localStorage | before a deletion | device | the mark, so what is unsaved of a deleted project could stay. Needs a kill in the middle of a deletion | no |
| Place in the list (browse-state) | sessionStorage | on change | window, project | the place. The docs say so | no |
| Plugin data and permissions, feature flags, language, side bar | localStorage | on change | device | the last minute of changes; can be set again. Plugin data was only read in the code, not tried | no |
| Preferences, word list, duplicate decisions | the host (only a browser without a host uses localStorage) | on change | device | not looked at further | no |
| Text in a field that still has the cursor, and a dialog that is open in front | nowhere | saved when the field is left or the page hidden | - | all of it since then, if the app crashes in front | see Open |

## 3. When is an app killed without the page being told?
- Android stops an app in the background: the page was told (visibilitychange hidden) when it left the screen, so everything that saves then has saved. The storage is what counts afterwards. This is the usual case, and with sessionStorage it lost every draft.
- Swiping the app away: the same, but at once after hidden.
- Crash, out of memory in front, power cut, force stop: nothing is told.
- Closing the window of the desktop app: pagehide, then the storage of the session is gone. Same loss.
Only reasoned, not tried: Android's WebView (no device): that hidden arrives, that it writes storage like desktop Chromium, and that a frozen background app doesn't get to its late localStorage write. Nothing in the code saves or restores the web view's state. Power cut: strict durability is asked for, a power cut wasn't tried.
Linux (FwLiteWeb): a new port at each start, so a new origin: nothing in the browser's storage outlives the host, IndexedDB neither. There the cure helps only when the browser dies and the host lives.

## 4. Choices
- A. One general store for everything (synchronous in front, IndexedDB behind). Would touch Autosave and the page for adding words, where the faults were. No.
- B. localStorage instead of sessionStorage: up to a minute late, and shared between windows. No.
- C. Force a flush: there is no call for it. Only closing the last page writes at once.
- D. The host's preferences: also right on Linux, but each letter would go to .NET, without locks for windows, and not when the host is gone. No.
- E. Built: sessionStorage stays the truth of an open window, synchronous as before. A copy goes to IndexedDB (strict). When a project opens, a window takes over the rows of windows whose lock is free, for its own user, in one transaction, and puts them into its sessionStorage before anything reads it. No old data to carry over: today's drafts stay where they are and get a copy with the next change.
- Waiting edits stay as they are. In the installed app the backend is in the same process and answers in milliseconds; edits only wait without a connection, which that app can't lose by itself. Redoing old edits days later is a risk of its own (the code says so).
- Half-typed words stay as they are. The loss is one word, and the cure would touch the take-over code that is being reviewed.

## 5. Found on the way
- My first version took over drafts of every user, so they sat in the window of somebody else until that closed. Found by the random histories (seed 3), fixed, in the test of two users.
- A page that reloads can start before the old one has given up its lock. It then got a new session, and a draft discarded later came back with the next reload. It waits up to 1.5 s for the lock now, with a test. In the random histories this showed 15 times in 60 seeds, but those were probably caused by the dev server, which had loaded the module twice after I edited it. Restart vite before you trust the script.
- Writes went one after the other, so a page that closes at once could lose the second one. Each has its own transaction now, without waiting.
- drafts.test "is saved by Back" failed 7 of 7: the demo (only used by tests) was set up before its page was there. It is set up after the drafts are back now, as a real project is. 6 of 6 green after it.

## 6. Open
- A change people see: a draft now also survives closing the app on purpose, for 30 days. The help page said otherwise and is changed. Without a signed-in user a draft is anybody's, as before.
- A dialog that is open in front during a crash still loses its text: it is stored only when the page is hidden or the dialog closed.
- Somebody who signs in while the project is open gets their older drafts at the next opening.
- A window that reloads just while another one opens the same project: both can have the draft then.
- If a later version changes what a dialog stores, VERSION in kept-drafts.ts has to be raised. Before, no draft could meet a newer version.
- A browser that restores its tabs after a crash can bring back an older sessionStorage, and that wins over the newer copy. As today.

## 7. Runs
- New tests (drafts-killed.test.ts): the two with a crash failed before the change.
- Real page (demo), SIGKILL 0, 50, 200 and 1000 ms after it was hidden: 16 of 16 kept. Measured on the first version, before the change of section 5 to the writes. Bringing back took 3 to 33 ms (132 once, cold), a write with a read 1 to 16 ms, on this loaded machine.
- Random histories with up to 3 windows, 2 users, 2 projects, reloads, closing, SIGKILL, forgetting a project: seeds 1000-1059, 1500 steps, 117 kills, no loss and nothing that came back, with the final store.
- Playwright (chromium), final code: 184 of 185 in 13 files (drafts, new word, comments, forgetting a project, two windows of adding words). Red: comment-on-meaning:65 desktop, a button not scrolled into view; 8 of 8 alone afterwards, not compared with the base. Before the last changes also unsaved-edits, unsaved-audio, commit-on-hide and others: 194 of 195, the one red is the demo fault above.
- Unit: 674 in the folders concerned with the final code, svelte-check clean. The whole vitest run passed 2487 on the commit before, apart from the browser project, whose browser isn't installed here.
- The test of the late lock fails with the wait taken out. Merges with claude/lab-addwords-design without conflicts.
- Scripts: /tmp/run/localstorage-scripts.
- Not run: WebKit, CI, .NET, the real app, Android.
