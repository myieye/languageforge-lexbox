# reader36: second reader of claude/lab-addwords-design (496012377)

Started 00:25 UTC, January 1. Worktree /home/user/wt/batch36, branch claude/lab-batch36.

## My list before reading the diff
Subjects: Enter on a removed word; word on the device from its first Enter; another person signs in on the open page; what was said stays when its word is saved meanwhile.
1. First Enter keeps the word: a second Enter, or the editor's save, makes it twice (two ids).
2. Kept at first Enter, then the typed text changes before the save: the old text comes back as a second word.
3. Kept, then saved: the keep is not forgotten, so a reload adds it again.
4. Kept, then the add is refused or cancelled: comes back for ever; or is forgotten though nobody saved it.
5. IndexedDB refuses or is full: Enter must still add the word, and must not hang on the keeping.
6. Killed between keep and save: back after a restart, once, with meaning, topic, recordings, photos.
7. Keep (late) lands after forget: a ghost word. Order of writes per word.
8. Two windows: window B takes the kept word of A while A is still saving it: doubled.
9. Other user signs in: the word of the first must not be saved by, shown to, or deleted by the second; and comes back to the first. User not known yet / server unreachable / signed out must not count as another user.
10. Removed word: Enter again must add a new id, not revive the deleted one; Enter held down or doubled: once; recordings of the removed one not lost nor attached wrongly; an undo beside Enter gives two.
11. Recording under way while the word is saved: the partial audio stays, goes to the right word, once; not left behind after the recording is done; recording cancelled: partial is forgotten.
12. Recording partial kept under another user's or another project's name.

## Findings
- Planted bugs (12, 5 of them the fixes undone): tests noticed U1 (Playwright), U2, U3a, U3b, U4, P1, P7. Not noticed: a slip of the finger / the way back (bin, arrow) taking a word without a meaning off the device; retryAll passing over words without a user; the old notice staying after the meaning. Each has a test now. Enter on an existing word beginning again was not noticed either: no visible effect, left.
- add-words-windows:38 was red in every mutant run because of the 30 s limit at load 15-30; green with a longer one.
- Fault, fixed (#316, #373 and up): Enter, bin before the answer, something else added, app closed while the text is still in the field: the word came back into the dictionary at the next start. The field's draft kept the word. Now the draft keeps it only while it is in the list.
- visits test extended: recordings that last several steps, slips, and a check after each step that the pieces are on the device. 15000 seeds ran into the 600 s limit at load 25, no failure shown until then.
- Open, not fixed: somebody else signs in on the open page DURING a recording or while a request is on its way, or presses Try again / finishes the meaning: saved under them. A database that never answers (neither works nor fails): words stay "saving" for ever and the page doesn't tell. Both from before.

## End (01:35 UTC)
Heads: #316 2dbd0ed81, #373 785c3e913, #355 70d1c0cda, #374 ca657019b, #349 dd629972f, #375 e5214086c, claude/lab-batch36 87a29f3a8 (contains all of them and the lab branch). Records of the six updated. CI run 53069070246 (fork-fwlite) started on 87a29f3a8, not waited for.
Ran on lab-batch36: 198 unit tests, 79 Playwright tests (page, windows, list, forget-unsaved), histories 91000-91023, visits from 4000000, 4100000, 4200000 (3000 each), svelte-check. #355: 33 and #375: 32 Playwright tests. All green. Once all 33 of #355 were red because its dev server broke when the branch was switched under it; green with a new server.
Worktrees: batch36 and r36b (the branches, local names tmp36-*).
