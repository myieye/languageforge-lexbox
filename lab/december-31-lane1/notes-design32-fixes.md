# notes-design32-fixes (start 10:52 UTC, December 31). Worktree /home/user/wt/fix32, branch claude/lab-design32-fixes, cut from 7c8ef3323
## Points of notes-design32
1 REAL, fixed on #399. autosave-histories.svelte.test.ts (3,000 seeded histories, 2 s; RANDOM_RUNS for more): 24 of 3,000 lost a text before. It also found a second one: the redo of a refused edit begins with loading the word, and if that load fails the edit stayed `refused`, uncounted. Now it counts as unanswered. 60,000 histories clean on #399, 20,000 on the combined branch.
2 REAL, fixed on #399 (not #336: the conditional save doesn't exist there; #336 keeps its check before the save). A conflict in the middle of applyChanges now says how many operations were applied before, because the earlier ones are saved. UpdateEntry(before, after) is gone from the JS interface on #185, the first branch without another caller. The tests of closing and reopening a project use updateEntryOverNewer, as the editor does.
  Limit: two operations of ONE batch that change the same text of the same word: the second is refused now (before: the last won).
6 REAL, fixed on #298: "Undo the merge to save it." or "..., and it has no text to copy."
8 REAL, fixed on #167. Each waiting edit carries its user (not the storage key, so old ones still load). Without a user: whoever opens the project next. Trap: the page knew the user only from the moment the project was opened, so after signing in as somebody else in an open project the new user's edits would have been the first one's, and lost to them. So ProjectRoleChangedEvent now carries the user too and is sent when the user changes. That also corrects drafts, kept audio and added words, which use the same value. Signing out never empties the last user (UpdateLastUser ignores null), so working offline later keeps the edits.
  Limit: another user's edit goes with the tab, as drafts do. An edit still in memory of an open page is redone there, whoever signed in meanwhile.
4 REAL, fixed on #399: applyEdit in merge-edit.ts, used only by the demo: own wins, only the difference.
7 (focus while recording) CAN'T HAPPEN: the only task with an optional field is the example sentence; its fields are drawn in a fixed order in the document (sentence, translations, reference), whatever the view's order, so the "Add audio" button is always first. With a recording there already the subject is complete. Nothing changed.
3 (replaced-texts.ts) STOPPED: the demo has no backend, so the rule would only move into the demo, and the backend would need a second mapping to the viewer's field ids. No code less.
## For #417 (lane 3)
Not touched. It will meet #keep (user, edits of others) and the catch in #recover. leaveToNextPage builds an edit by hand: it needs `user` too, or the text goes to whoever opens the project next.
## The two red tests of forget-unsaved.test.ts (first priority, from 11:30)
Reproduced at 7c8ef3323: 1 of 4. Not caused by one of the three branches: src/home, the deletion and the tests are the same in fc22d76ea. The tests waited until the project was no LINK in the list. A row stops being a link when the deletion begins ("Deleting..."); the page was closed then, and what isn't saved is forgotten only after the deletion. A race, so CI's speed decided.
Proof: with 800 ms put before the forgetting, the old wait fails 2 of 2, the new one passes 4 of 4. Without it the whole file passed 8 of 8. The new wait: the row is gone, which the app does only after the forgetting. What the tests ask for is unchanged. The file exists only on the combined branch, so the fix does too.
Remaining, real but tiny: whoever closes the window while it says "Deleting..." can leave unsaved text behind on the device. Not fixed.
## Three tests changed their meaning with the demo (point 4)
sense-removed-unsaved-edit: they expected the text typed in a deleted meaning in the stored word, which only the old demo did. Now: the edit is sent for the deleted part, nothing of it is stored, and the other meaning is untouched.
## Lane 3
claude/lab-batch33-lane3 at f87ed9316 merged. leaveToNextPage keeps the user (test).
Open there: a text that a REDO finds replaced (#recover) is not among the "just refused", so a reload within 3 seconds still takes that message along.
## What ran
.NET: FwLiteShared 67 (SyncService, ProjectServicesProvider, SaveOverNewer, SaveIfUnchanged), LcmCrdt 11; on #185 15, on #167 1.
Playwright in Chromium: combined branch 367 tests: 362 passed, 3 were those of sense-removed (corrected), 2 of plugins/sandbox time out in this container, also at 87e160d08. #399: 129 of the same kind, the same failures, plus "plugin writes require user approval", which fails there without the changes too (3 of 4; #336 has the fix). #185: 80 of 80.
Final branch aed59e5e8 (with lane 3): Playwright in Chromium 125 of 125 (forget-unsaved, merge-words, unsaved-edits, sense-removed, allomorphs, recording focus, tasks), WebKit 16 of 16, vitest 1,391 in the related folders, .NET 67, svelte-check, eslint of the changed files, no drift in the generated types.
Pushed 11:53 to 12:02 UTC. No CI started by hand; pushing to the pull requests started their automatic runs, not read.
