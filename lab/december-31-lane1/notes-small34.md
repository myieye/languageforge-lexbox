# notes-small34 (start 19:26 UTC, December 31). Worktree small34, branch claude/lab-small-screens-34 from e0e22f30a
## 1 Photo without a word, second visit: what could break (written before the code)
Design: a word with only a photo for a line of the list stays in the device's store after it is saved (as if the visit went on), and is on the card when its line comes back. All saving goes the old ways.
1 two windows with the list: the photo belongs to the window it was taken in until that ends; the other one must not put its word there
2 connection lost at the start or when the line comes back: the photo stays, nothing is marked as failed
3 somebody wrote or recorded the word meanwhile (synced, Tasks): no longer the photo's turn; their word stays, the line counts as answered
4 somebody deleted, merged or changed the meaning of it: the photo doesn't come back by itself; what is said is a word of its own
5 a photo of somebody else for the same meaning: never taken (only what this device keeps)
6 the bin on a photo of an earlier visit: takes only what this page added (hasMoreThanAdded), and the undo keeps it on the device
7 "unsaved on this device" before deleting a project: a saved photo doesn't count
8 another person signs in on the device: doesn't see it (user on the stored word)
9 app killed between saving and noting that: same id, so no second word
10 app killed while the word for it is recorded: photo and pieces together, as today
11 the photo arrives from the store after the line is shown, or while something is recorded
12 list closed or replaced, second photo for the same line
1 DONE: #349 d8f17c4f7+af466c729, #375 f468b435f+98a948cec, lab. Real app (built here, browser killed): photo, end of list, round arrow, say: one word; also when reopened at the line. Random histories 2,500 without loss.
2 lab 8bb806a54 (count, autosave.onGivenUp), 3 #268 6fb5369d0 + lab 613e373ff, 4 #412 a83e0d37a + lab 08cf9f426 (merge picker) + #351 text, 5 lab 39e7d2a14, 6 new #422 (claude/diff-by-words), 7 lab 639ddb383
2, 5, 7 and the merge picker touch lane 2's #190, #144, #298: only on the lab branch.
Ctrl+E elsewhere: not one line (the new word has to be opened or shown somewhere), so the text says where it works.
Batch 34: unsaved-edits:579, 63ee5914a on claude/lab-batch34: the message waited for getMergedInto without an end. Now one second.
8 special-letters:202: three CI runs (52908447085 line 209, 52945997093, 53006728390 line 220). Cause: SpecialLetterRow.update() runs in a timer after a click and took the picked letter away. Chromium holds timers back after input until the next frame. Same red line with timers held 120 ms or more. Fixed on #343. :50 is red in none of the 355 newest FwLite runs; here only red when it ran into the time limit at load 37, before its first letter.
field-above-add-button:10: only the typed line is scrolled into view (both browsers): 9 px of the gloss, 3 px of the definition stay cut (0.775, 0.925 as on CI), by where the field was before. #350 had scroll padding for it; 1cd6ee451 took it away. scroll-pb-4 on the lab branch, test from two places. Not on lab-batch34.
Not done: WebKit for the merge picker's Down (its test needs CDP).
