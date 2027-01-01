# notes-judge37
Branch claude/lab-guards37, worktrees judge37 (main), judge37b and judge37p (pull request branches). Started January 1, 07:24 UTC.

## Causes
- Seeds 23, 28, 31: FW Lite moves a meaning, a FieldWorks user edits it meanwhile. Chorus leaves it in both words, one under a new id. Two FieldWorks users get exactly the same
  (SameAsFlexUsersTests, 9 kinds of edit, both orders of sending). BrokenOwnership and Damaged in those reports came from the check, which didn't know the second one: the files are fine.
- Seed 17: FW Lite deletes a meaning whose gloss a FieldWorks user had just changed (the delete wins, a settled rule), and another FieldWorks user who knew neither adds an example. Chorus brings it
  back as that user has it. The same with three FieldWorks users where the deleting one has received the gloss. The logged FailException is the check's own.
- Restores 7, 57, 61: right. 7 is in the FAQ. In 57 and 61 the place of the move was deleted too, so the part is back where it was: sentence added to the FAQ.
- "Links and homographs" was no hang: OldLinkHistoryTests dated every history to the same day in one project, so each replayed all before it (18, 40, 126 s for 30, 60, 120).
  Now one after the other: 600 in about 3 minutes. Seed 188 would have failed in run 2 too: known differences weren't in the test. Each has to have its exact reason now.

## Product
- 74f7a08e2 kept texts only. Domain, picture, translation, custom text and part of speech, and everything in an example that FieldWorks moved by itself, were still lost. Fixed with failing tests.
- 8f60fc5d7 is right. It only tries the upgrade again at the next start of the process; on a phone the process can live on after the app is closed. If it never succeeds, the project can't sync until an app update.
  Pictures and recordings are still uploaded before the sync is refused: harmless, their edits follow.

## Checks and runs
- Pairs: exact text of three findings only, and TwoFlexUsers_LoseTheSame checks that two FieldWorks users get these.
- Local: random merges 2-31 green (68 tests with the oracle and the controls); restores 1-80 green, 3 with a part in its old place; final selection after merging red36: 317 + 63 + 27 + 41.
- Run 53106485915 (old head 912208828) red: links (seed 188 only), restores with the older app (7, 57, 61 only), random merges (17, 23, 28, 31 only). All three are fixed on the branch, not run on CI again.
- Pull requests: #385 54abe89cb, #331 6d3959d21, text of #257.
