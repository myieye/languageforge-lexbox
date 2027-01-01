# faults149: fixes of open faults, December 31
Branch claude/lab-open-faults, from 87def3f4e, head 86ee9b77f, all pushed. Work folder /tmp/run/faults149: `. env.sh` gives bt, t, h, cm, cmi; p/00NN are the drafted patches one by one.

## Where each fix belongs (nothing put there yet)
Found by looking for the changed code in the branches. "Checked" = the code it changes is in that branch. The others are my best guess.

| No. | Commit | Belongs to |
| --- | --- | --- |
| 1 | 6121a4ad1 | #385 (moved-into-deleted-late), checked. Its test MergesKeepWhatLiteTypedTests is of #391, its WordJudge line of the sync checks |
| 2 | 80af5301c | #389 (merges-for-older-apps) |
| 3 | 098828809 | Harmony part: Harmony fork PR with dynamic changes; the setting in LcmCrdtKernel: #288 (merge-dynamic has MissingEntityHandling), checked |
| 4 | fa1cd71b6 | #385, after 1 and 3 |
| 5 | 52c8d0e0f | #222 (custom-fields-3-sync), checked |
| 6 | 3fb666392 | new, on develop. HubSendReceive.cs goes with the simulator, the test with #258 |
| 7 | 91abf6168 | #214 (reset by the new server); needs its RecordRepoResetAsync and SentToFieldWorks |
| 8 | ef23a3298 | #188 (harmony-fixes, has TryPushNewer), checked, and its Harmony PR |
| 9 | 44faf7493 | new, on top of the pull request with HideUntilFinished (project templates); develop lacks that option |
| 10 | 6247d4f06 | the text: the restore screens (#144) together with #328 (allomorphs shown); the subsense part was already cured by d0d059126, only on the combined branch |
| 11 | 46aa4e08c | #167 (drafts-in-dialogs, has Drafts), checked |
| 12 | 174d78cc2 | #258 together with #180: HasWholeFwData is only in the first, MarkFwDataReplaced only in the second, checked |
| 13 | 80bc41fb5 | #298 (merge-dynamic-screens), checked |
| 14 | 01f12141d | MovedIntoDeleted: #385. SnapshotAtCommitService: new, on develop, checked |
| 15 | c1ed19e16 | only on the combined branch, none of the merge branches has the routes |
| 16 | 67b7920e5 | new, on develop, checked |
| 21 | 8884fa0b7 | tests of three pull requests; can go with the sync checks |
| 22 | 2f5bc6518 | #389, with the custom fields and recordings of merges |
| 23 | 796ada162 | goes with the subsense and link fixes |
| 24 | c187c7037 | release 1 / new on develop |
| 25 | 86ee9b77f | with the foreign key migrations |

## Changed against the drafts
- 2: a using was missing. 5: the extra batches of 1000 are gone, AddChanges already makes commits of 100 in one transaction.
- 3: the history also failed for an edit whose create is there but dated later (a clock was ahead). Now FindAtCommit in HistoryService. Added to the test.
- 10: the subsenses were cured before; kept one test (a parent that was moved away) and the text.
- 15: the drafted test passed for undo-merge without the fix. Now it looks at the routes.
- 22: the draft returned early in TheOppositeMergeOnBothSides with the setting off. Now that case asserts what holds: both texts are there, nothing else. Known limit: a text can be there twice.
- 24: it guards version 3 (0 to 3 are four lines), not 4. Release 1 has 0 to 3.
- 21, 22, 23, 25 are tests that pass at once; there is nothing to see fail. 24 the same.

## Thought through
- 3: older apps still throw until the create arrives, and store nothing, so no old app has a different state. No model version needed. An edit by a newer version still blocks FwHeadless. One weakness: a bug that loses a create now shows as a warning in the log, not as a failed sync.
- 8: parts are the oldest first over all devices, so what has arrived is always a complete beginning, and fault 3 doesn't come from it. Exception, as before: when a part is refused for good, newer edits are still sent without it.
- 12: OutdatedMergeTests.ADamagedProjectFile passes without the fix too; the other two tests fail without it.

## Open
- 19 not done. The draft looks right and does what EntryLinks already does when a merge drops a repeated link (TakeVariantDetailsChange). Questions first: AGENTS.md wants no new change that emits; and when the repeat came from a merge that is undone, the link that stays keeps the other's types. Only before model version 4 is released.
- 17, 18, 20, 26 to 35 not looked at.
- UndoMerge of a word whose create is dated later: MergeOutcomes.IsStillGone would fail for that one change in the history. Very rare.

## CI, compared with 53042010137 (87def3f4e, all green)
- On 86ee9b77f: Fork FwLite 53054458020, Fork API 53054459947 and Fork Harmony 53054462127 are all green, with the simulators and sync checks.
- Fork FwLite 53051230083 on 46aa4e08c had one red UI test, in both tries: field-above-add-button.test.ts in webkit 3/8 (the field was 78 and 93 % in view). None of these commits changes that layout, 10 of 10 in Chromium here, and green in the next run. Cause not found, so keep an eye on it.
- "LcmCrdt tests" took 36 minutes instead of 23 (27 in the run between). Runners vary from 21 to 35, and the limit is 65. Not explained.
- Fork UI (the lexbox screens) was not started: nothing of it changed.
