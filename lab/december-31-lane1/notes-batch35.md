# notes-batch35 (start 21:00 UTC, December 31). Worktree batch35, branch claude/lab-batch35 from aa26c7fd7
## Own list of what could break (before the code was read; the list in notes-small34 had been seen)
Photo + word later: 1 photo saved in window A, page reloaded, B still open with the same line: both say a word -> joined twice; 2 the stored photo is taken for the word while its own save is still going (second id); 3 word saved, killed before the store forgets the photo -> after the reload the photo waits again, and another word is put on it; 4 the word is typed, connection lost, reload: stored word has photo+text, server only the photo; 5 undo of the bin on a photo word that came back; 6 list replaced by one with the same ids / other meanings on the same line number; 7 list closed: the photo stays in the store for ever, or is thrown away; 8 A's photo, B signs in, B says the word: own word, A's photo must stay A's; 9 the photo word deleted elsewhere -> patch on nothing -> what was said is lost; 10 the store refuses (full, IndexedDB off); 11 second photo for the same line after the word was added; 12 sentence/gloss lost
Count: 1 word counted, given up later, then edited again and saved: count too low; 2 given up twice: minus two; 3 leaving the task drops the callback; 4 the text of another task's word
One second: 1 answer after 1 s that it was merged: two messages; 2 page closes within the second -> message lost; 3 next edit saved within the second -> stale message; 4 several refused at once
Letters: focus moves to another field without event; dialog closed while the timer waits
History: undo elsewhere (another window), history of another word, reload twice
Scroll: field at the end of the page, WebKit, large text field taller than the view
## Part 1 (21:45 UTC)
Random test added-words.visits.svelte.test.ts (300 histories, 2 s; run with SEED, COUNT: 16,500 clean). Faults found by it:
- a typed word that waits for the dictionary's answer was taken over by two windows (its new window wasn't stored): thrown away in one, added by the other. #355 4da0190c2, #374 0616b1aaa.
- the photo of the one before was used for the word of somebody else who signed in on the open page; a photo whose removal failed came back with its line and stayed after the connection was back. #349 a58a543b9, #375 41eab33bc.
- #343 17ce3050e: since 606652c61 a click into the text left the picked letter, and Enter typed it.
Two test files on combined: onGivenUp (no unit test before), leaving while a word is said (on lab only).
Plants: noticed: photo with word stays stored, photo of a deleted word kept, nobody answers = deleted, no limit. NOT noticed, tests added: lock let go at once, given up not told (refused, redone; Playwright has the first). Equivalent: adopted without user.
Left: two edits of one word in a task, the first refused and the second saved: count one too low (rare). A second photo for one line: after the bin the first one isn't on the card at once.
## Part 2 (23:05 UTC)
Lane 2 87def3f4e merged without a conflict; b35-lost.py: no line of either side lost. restore-meaning and merge-4-screens recorded as merged without change. #407 differs here only by custom fields.
Svelte filter: compiled every component without it: only the four codes appear (viewer 181, web app also legacy_mode and event_directive once each, not hidden).
Wrong at first: histories 6 and 7 (add-words-histories) red here at load 12, taken for time limits; CI showed they fail every time. The test had not been changed with #349's photos.
Plants in the browser: undo not shown, given up is counted, no room below: noticed. Picked letter kept when the field changes: not noticed, Tab and a click clear it already.
history 22 (FIRST_HISTORY=22): red 6 of 8, the text is in the field (printed its drafts). Baseline on 63ee5914a couldn't be compared: another error there in this worktree.
Building FwLiteWeb while Playwright runs rewrites the generated types and reloads the page: two red tests.
Not run here: WebKit of set A beyond the 210, set B (/tmp/run/b35-set.sh).
