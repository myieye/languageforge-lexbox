# batch28 (started 20:05)
Merged ci27, finds27 (no clash). Own risk list on the bin before testing:
R1 bin while recording: end() puts the word back with removed=true -> next start or next action deletes it with the recording.
R2 correcting an unchecked word to the text of a word that waits for its removal: found, dropped, then deleted.
R3 hasMoreThanAdded doesn't know `sent` texts. R4 #close doesn't wait for a removed word that is still saving. R5 removal failed at start, then edited. R6 undo while saving. R7 two windows, lock freed.
Head a585ab039, CI 52836675785 (Fork FwLite), 52836679365 (Fork UI). #391 (37ad12b3f) is in. #393 (hold = only the menu) isn't.
Fault R2 fixed: #316 0f0ab8f49 + a72dfc758 (the first alone broke undo of a word being looked up), up to #355, #349, #373-#375. R1 can't happen (page inert while recording). R4, R6, R7: no fault.
Known limits: R3; "1. person / 2. person" becomes one prompt.
Plants: 8, 7 caught; `sent` had no test, now it has.
Traps: a .NET build in the same worktree reloads vite's pages (task-histories failed twice for that). add-words-windows:38 loads 9 pages: 15 s alone, over 30 s at load 13.
