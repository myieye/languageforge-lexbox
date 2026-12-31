# reader33: reading claude/lab-batch33-lane2 (8966b5c2e). Worktree /root/wt/reader33, branch claude/lab-reader33-lane2. Logs /tmp/run/r33, app /tmp/t33 (ports 5970-5979). Started 13:05 UTC

## Own risk list (before reading code)

1. Late text writes into the field somebody is typing in: open editor has unsaved text -> either the automatic write is overwritten, or the typing is
2. The automatic write runs while the save bar (#399/#390) keeps a draft made from the older word: "changed while open" for something the app did itself; endless prompts
3. Mark "reviewed": automatic edit makes a word unreviewed under the user's name, or counts as reviewed by them
4. Restore version/undo before the late text: text written again by next sync; restore of the whole merge
5. KeptFrom computed: wrong name after an unmerge/delete/chain; slow for big histories; label on a commit with several changes
6. FieldWorks sync: automatic write by FwHeadless too (two writers)? read-only member never writes; label for old app
7. Focus moves (#412) that steal the focus while typing: sync reload, restore, resolve; on a phone opens the keyboard
8. Arrow keys: list rows vs multi-select shift+arrows, stepping prev/next word, contenteditable, menus opened over the row; grid with virtual list: focus on a row that is unmounted
9. Several Restore messages: over dialogs / phone bottom bar / save bar; dismissed one by one; Restore of B dismisses A's; Escape; stale messages after switching projects; limit of visible toasts (sonner 3) hides the only way back
10. ReviewBar + writing system order; SubjectPopup focus after closing: goes to record button or combobox, which is gone
11. WebKit: timing of the new test (toast covers what is clicked)

## State 13:55 (all pushed unless said)

- WebKit #380: both red tests are the tests' fault. several deleted words: six dialogs, WebKit draws a dialog in 2-3 frames of 350-800 ms here (also without any notice, so it isn't the pile), 47 s in all; #144's branch gives 30 s, the lab 60. test.slow() on #144 fdcab0abb. restore-version:151: a fixed 3 s against a slow page; the version of #406 (answers when told) put on #380. Real WebKit here: 22 of 22 on #380. No fault for Safari users.
- Lab run 52969724065: WebKit open-project-link "slow answer" red twice: the test sent two links before the first was looked for (EventBus uses setTimeout); app right. Fixed on #372 ab3b72a42.
- lab-unexplained-2 merged. #288 read: no fault. New test: order of the other components equal in both apps (b1b51fdc5). Its lab had a clash: #418's test looks for role=table, #412 made it grid -> would have been red. Fixed.
- #407 53ce5ff18: message about late edits named the word (and part of speech) by the first ws by code ("ساق" for "mguu"); "Go to word" left a plugin's unsaved work without asking.
- #412 9a737aff0: focus lost after a message's button (keyboard, screen reader, and typing after a mouse click). svelte-sonner bug.
- Lab only: focus lost when a word is deleted from the list (needs 3 branches).
- App with real server code, 3 devices, 340 robot steps + by hand; 64 typed texts: 0 without a trace (13 in drafts, rest live / in deleted meanings / replaced by a later edit of the same field, in Activity).
- lab-http route of the try-out now does RestoreLateParts, TakeLateEditsAlong, SyncDate.

## State 14:12

- CI limit: "LcmCrdt tests" of run 52969724065 was cancelled after 45 min (33 in everything): the late-work tests add too much. Split in two jobs in the lab's workflow.
- Second robot round (380 steps in all with the first; 46 more typed texts): 0 without a trace. FieldWorks sync: 48 changes, then 0; server = replay = FieldWorks (known order noise) = all devices.
- It found: text written TWICE when two people merge the same two words and a text has spaces around its parts (the merge page trims, the automatic write didn't). Also a text of only spaces became "own; ". Fix in MergedTexts (only for IsOnlyInLite), 3 cases red first. On #407 + lab. Not rerun: all 7,036 small histories (only the sample).
- "Later wins" on one field, both offline: the earlier text is only in Activity (4 of 110 texts). Known, not new.
- Plants (12): noticed 1 (open-notice), 9 (label order), 3 (phone focus), 6 (homograph number), KeptFrom of several. Not noticed, test added: pile while a dialog is open (#144), focus from a dialog (lab), two meanings of one word (#407), read-only member (#407; the writer refuses too, so no harm). 4 (combobox of SubjectPopup) noticed by the screen reader test.
- #412 27d3272e7: type error of my own in 9a737aff0, seen by CI; fixed. Its other red test LeavingWhileWaiting is known (#179).
- Open: more than 6 deleted words in a FieldWorks project hide the oldest message, which has the explanation; after "Add meaning" the focus is on the button.

## FINAL (14:35), lab head 3b6c6de5e

- Heads: #144 bd80ce62d, #302 dd63da343, #380 86c342774 (CI green, WebKit included), #406 68f249ff5 (contains somebody's 560e42faf), #407 c1abe3d4e, #412 27d3272e7, #372 ab3b72a42, #288 b1b51fdc5. PR texts updated: 144, 288, 372, 380, 407, 412.
- .NET on the final tree: LcmCrdt merging 295, FwLiteProjectSync merges + late work 299, FwData merges 151, all pass. UI: 233 Chromium tests, 2 failed at the cold page load and pass alone. svelte-check 0, eslint 0, i18n nothing new. Storybook and the launcher don't run here.
- No CI started on the lab head, nor on #407, #372, #288 (stacked: no CI by itself).
- Whoever puts #352, #412 and the letter finder together needs "focus on the word in its place" (EntriesList watch.pre) from the lab; the workflow's split job too.
- WebKit here on the final lab tree: 56 passed, 1 skipped (messages, restore, list by keyboard, merge activity, review label, open-project-link). Chromium restore + screen reader + messages: 58.
- Worktrees left: r33-380 (detached, for #144..#406/#372/#288), r33-407, r33-412, reader33. App: /tmp/t33 (start pg.sh, vite.sh, app.sh, srv.sh; ports 5970-5979), stopped.
