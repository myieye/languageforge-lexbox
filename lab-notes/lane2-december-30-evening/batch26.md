# Batch 26, lane 2: claude/lab-batch26-lane2, from claude/everything 5f0d5495a

## In, one merge commit each
| Merge | What | Head merged |
|---|---|---|
| c49b0a3f2 | claude/lab-speed-fixes-on-batch25: batch 25 of lane 2 (#355, #349, #357) with #362 (Harmony 21) and #363 | c90f18131 |
| f67543e25 | claude/lab-save-word-on-everything: #356 (Harmony 20) | 3afa11acd |
| 46a8d81c0 | claude/lab-batch26-lane3 | a753ecfec |
| a21553e76 | the same, newer: #366, #367, #368, newest #133 and #352. | 326e73d4c |
| 96cc61da8 | the same, newer: #369, #370, #371 (sync: lost or stuck meanings), which touch MergeSync and SyncContext | 6cceb8e06 |
| 3106c539a | the same, newer: the review of today's viewer fixes, mostly tests | 2d912b84a |
| 666f71e1f | my own: two needless casts in lane 3's long-definition-row.test.ts, which made the lint job red | |

Head: 3106c539a. Lane 1 can fast-forward claude/everything as long as that is still at 5f0d5495a.

## Clashes
S = git showed it, N = git did NOT show it.
| Pair | | Solution |
|---|---|---|
| First start (#346) + default view (#333/#334): App.svelte, view-service + test, getting-started.md | S | claude/everything had solved it already. Its side everywhere |
| BrowseView.svelte: card, row of special letters | S | claude/everything's side |
| BrowseView.svelte: `viewOptions` | N | git declared it twice, 60 lines apart. One is left (doesn't compile otherwise) |
| AddWordsView: special letters + word list | S | SpecialLetterRow, then the footer with inert/hidden |
| TypedWord: special letters + word list/two windows | S | `lettersAttribute` plus `bind:value={() => draft.word, setWord}` and the enterkeyhint for lists. No `oninput`: setWord forgets when emptied |
| added-words.svelte.ts: word list + "the store cannot clone a proxy" (ea74f1ace) | S | `...(prompt ? {gloss, glossLanguage} : {topic: $state.snapshot(this.topic)})`. Taking lane 2's side brings the data loss back |
| Lane 3's test of that | N | `addText(undefined, 'ulimi')`: with lists the prompt comes first |
| What's new, add-words.md, sync-dialog.test | S | Both |
| comment-on-meaning.test, comments.md | S | claude/everything's side (`.first()`) |
| *.po (8) | S | Union of the entries, then i18n:extract |
| CrdtFwdataProjectSyncService `fwdataChanges += merged.Changes` | N | Must be there once: two branches had put it back. It is once |
| #356: Harmony lock taken twice throws | - | Read: only SaveTogether (nested calls join) and the 4 writes of LocalCommentReadStatusService take it, none calls another |
| #363: which edits touch one word | - | A list of allowed change types, so the newer ones (default view, custom texts, subsenses) only cost a full read |

Later merges of lane 3 had no conflict. After every merge a script compared the lines of both parents with the result: nothing lost.

## Not in, seen on the way
- f82a28fc4 on claude/merge-dynamic (keeps FieldWorks' texts of a meaning combined with one that is in another word by now) and its merges in #357 and #362.
- 237a16dae, a new test for #344. The newest commits of claude/add-words (#316): the $state fix isn't on that pull request as far as I saw, only here.
- Lane 3's open fault: a photo added while the backend is stalled lands on the first word. Not looked at.

## Checks
At the final head 3106c539a: svelte-check 0 errors; eslint 0 errors on all viewer files changed since 5f0d5495a and on CrdtSyncButton (the whole eslint run was killed for lack of
memory); i18n:extract leaves no change; 31 Playwright tests of the last merge; vitest for autosave, is-short, text-direction.
At 96cc61da8 (same backend): FwLiteCore builds, generated types unchanged; no pending model changes in FwLite and LexBox;
MiniLcm SyncContext 15, LcmCrdt SaveAtOnceTests and order 203, FwLiteProjectSync merges, moves, comments 267, Testing SyncWorker/InterruptedSwap 68 (ACorrectionOfTheOldForm_ReachesIt, red
in #149's CI, passes here), FwLiteShared 68. All passed.
At a21553e76: vitest 2039; Playwright 154 (saving, restore, merge, review, keyboard, right-to-left).
At 46a8d81c0: LcmCrdt 732 passed, 4 skipped (save at once, comments, review, variants, snapshots, db model); Playwright 122: 119 passed, 3 in add-words-windows ran into the 30 s
limit at a load above 20, and passed with a limit of 120 s in my own config.
CI: Fork FwLite 52751497190 and Fork UI 52751500951 on 3106c539a, Fork API 52749116933 on 96cc61da8 (only viewer files changed after it).
Fork UI 52749120845 was red from the two casts. Cancelled: 52730991808, 52735277650, 52734778536, and my own 52749112912.
Not run: whole suites, WebKit/Firefox, sync checks and simulator, Harmony's own tests, svelte-check of the lexbox frontend, kind/integration tests, the app by hand, docs build.
