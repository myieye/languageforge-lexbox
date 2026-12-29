# reviewedbuild notes; start 14:52 UTC Dec 29
- Part 1 in /home/user/wt/reviewed, branch claude/reviewed-mark on #267.
- Rule in LcmCrdt/Data/ReviewQueries.cs (one SQL text for one word, many, all). Types that move parts are listed there; WhatTouchesAWordTests.EveryTypeOfChangeIsKnownToTheRule fails for an unlisted type.
- API: GetEntryWithReview, GetEntryReviews, MarkReviewed(CheckedEntry[]), RemoveReviewMark; option NeedsReview on the query options (not gridify); HistoryService.ChangesSinceReview; feature flag Reviews.
- ReviewMark.CommitId instead of adding the own commit to Seen (table only, not the stored JSON). Equal lists replace, strict subsets don't.
- Seen also keeps the current mark's own list (commits this device has), so the list never gets shorter: this answers the critic's worry.
- A change of an unknown type counts as a change here and can be cleared; a newer app finds it by AuthoredModelVersion and the versions that list the type.
- A mark on a deleted word can't be tested with a restore on this branch (no restore): test it on everything.
- 15:35 UTC: PART 1 DONE: #304 (draft, base claude/keep-unreadable-changes), 103530dc5. sena-3 live project needs no renewal on this branch (LiveSena3Sync passes).
- Scripts: ci.sh in the session scratchpad commits all + pushes; /tmp/run/keep/rv.sh <filter> builds and runs LcmCrdt.Tests.
- The coordinator's question (A's edit and mark arrive between B's load and click): right already, test AnEditAndItsMarkThatArriveBetweenLoadingAndMarking.
- EF SqlQuery with row types adds them to the shared model and breaks VerifyDbModel; ReviewQueries reads rows with ADO.
## For part 2 (not started)
- Branch claude/reviewed-mark-screens from claude/reviewed-mark, merge claude/list-state (#162, 8dc173730).
- Demo API: getEntryWithReview, getEntryReviews, markReviewed, removeReviewMark throw; `reviews` isn't in supportedFeatures. Build them in memory, and changesSinceReview in the demo history service.
- Load the word and its review in one call (getEntryWithReview), keep `seen` with the shown word, hand it back unread. After an own save, refetch BOTH, or the own edit makes the mark stale. Never install a newer `seen` than the text on the screen.
- needsReview goes into the query options beside gridifyFilter; #162's URL state needs a field for it. historyService.changesSinceReview(entryId) gives IProjectActivity[]; ChangeSummary knows 'reviewMark'.
- Show the button only with features.reviews && features.write; viewers and commenters still see the state.
- Events: marks raise entry-changed on own writes and on sync (SyncResultsProcessor). The sync part has no test, check it in the real app with two devices.
- Batches of marks have no own summary in the activity ("100 changes").
- Docs under docs/site: nothing written yet.
## For everything
- Version 7 in the constant; ReviewQueries.MovingChanges/CreatingChanges and the test's list need the merge changes (#288: rule on claude/lab-reviewed-mark-on-merge), variants, reversal entries, custom fields, restore. TheRule test fails until decided.
- Add the test: word deleted, marked offline, restored = changed since.
