# Batch 25, lane 2: claude/lab-batch25-lane2, from claude/everything ed81b7891

## In
| What | Head merged |
|---|---|
| #310 reversal test | 1a146cf96 |
| #111 one test | cdf08810f |
| #243 (only #111's test is new) | 8d253aad4 |
| #344 pods without a database | ac38a09de |
| #355 add words, two windows | ae11d90b1 |
| #349 word list | 1825dd549 |
| #357 refused merges | 2c3be3d9d |
| #354 comments on a meaning (beta flag, off when released) | 7a93c7e26, through its lab branch 8e525fb2c |
| #346 first start | aa631eae2 |
Not in: #356 (under review), the default-view version of #346 (see below), lanes 1 and 3.

## Pairs that clash, and what the second one must change
| Pair | What the second must change |
|---|---|
| #357, #306/#342 merge in a fork | Log line moves to MergeInFork; MergeSync.Result has one Changes and Refused; no SyncHomographNumbers there |
| #354, #331 | Both flags in the beta list |
| #354, custom field filters (#321) | Demo filter: unread by set, else missingFilters or customFieldFilter |
| #354, #332 (labels) | NOT shown by git: tests looked for "Conversation", "Start a conversation…" and "Reply…". Now "Start a conversation", "...". The page has that button twice when nothing is open. comments.md named the old button |
| #346, #316 | PreferenceKey: SidebarOpen and StartView. The card sits between the header and `filtersReady`, and looks at query.search |
| #346, #331/new home screen | The line for an empty device is inside `localProjects.value`, below "What's new" |
| #346, #321 | ViewService takes a CustomFieldService: its new test needed one. The docs no longer say that custom fields are missing |
| #346, recordings in fields (docs) | getting-started keeps the paragraph on recordings; the tip about FieldWorks Classic became the section "Choose how your dictionary looks" |
| #346, What's new | Its test of links didn't know anchors like `{/* #choose-your-view */}`. Same line as lane 3 has |
| #349, What's new | id `word-list` was taken by the list of words: the new one is `collect-from-list` |

## What's new
One line: `collect-from-list`. None for comments on a meaning (off for released users), and none for #346: choosing a view isn't new.
(`choose-look` was taken out again in 100d7e265, now the head.)

## Clashes with the other lanes (against 9be16ec3d of mine)
Lane 1 (c9e818f1a): only FwDataMiniLcmApi.cs, where words get their form back at a move. claude/everything has the same clash, it isn't mine.
Lane 3 (1633a7d6a), only because of mine (the others clash with claude/everything too):
| File | Solve |
|---|---|
| view-service.svelte.ts, start-view.svelte.ts, StartViewCard.svelte | See "Default view" |
| BrowseView.svelte (clashes with everything too) | Card above lane 3's EntriesList block, inside its ready check; `viewOptions` next to `listHeader` |
| EntryView.svelte | Keep my commentSummary (it replaces entryUnreadResource) and lane 3's toggleComments/commentsPanel; CommentDialog with my props, `bind:open` through toggleComments. Check with comment-on-meaning "keep the keyboard focus": both set the focus when the panel opens |
| AddWordsView.svelte | SpecialLetterRow, then my footer (inert, hidden at the end). Try the row above WordListPrompt |
| TypedWord.svelte | My `bind:value={() => draft.word, setWord}` plus lane 3's lettersAttribute. Its forgetWhenEmptied is part of setWord |
| whats-new/entries.ts, its test | Both lines; with lane 3's there are about 20, so the oldest may go. The test line is the same now |
| add-words.md, getting-started.md | Both texts. "Choose how your dictionary looks" says where to change the view: lane 3 has views.md, so link to it |
| *.po (8) | $S/po.py on the unmerged files, then pnpm run i18n:extract |

### Default view (#333, #334) with the first start
claude/lab-first-start-default-view has it solved, from before custom fields and "open faster". Take from it:
1. StartView gets `loading` (true while load() runs), and openWhenLoaded waits for it: add `startView.loading` to lane 3's `loading` array.
2. `defaultOrAnswer(views, default)` and `comparableDefault(views, default)` (d64076f60): use the first in currentView and for viewAtOpening,
   the second for choiceToKeepAtOpening and in #storeChoice. The views there must be made with the custom fields, as lane 3 does.
3. selectView: `void startView.answer(view)` before #storeChoice.
4. StartViewCard asks only if `viewService.ready` and there is no `viewService.defaultView`.
5. Its tests: opening-view.svelte.test.ts (deleted default), start-view-card.svelte.test.ts (a view service that is ready).
My `?? this.views.find(v => v.id === String(startView.view))` in currentView goes away then.

## Pairs that meet for the first time (T = automated test, H = tried in the running app with a real project, no FieldWorks)
| Pair | How | Result |
|---|---|---|
| Card about the view, page for adding words | T new-features-together, H phone | Not asked there, and adding words doesn't use up a question. That page says Word and Meaning in FieldWorks Classic too, as #316 decided |
| Card, small phone with keyboard | T start-view (320 px, searching) | The first word is in reach |
| Card, line for an empty device, What's new, new home screen | H phone | A new person sees the line and no "What's new"; after the first project the line goes |
| Card, view picked, comments | H phone | Comments say "Sense 1: ..." in Classic |
| Word list, merged word | T, H with two windows | The meaning then shows the word that stayed, at once; undo brings the first one back |
| Word list, deleted and restored word | T, H | Gone, and there again |
| Word list, phone keyboard (340 px high) | H | Works, the field's lower edge touches the bar with the microphone (older than this batch, #316) |
| Comment on a meaning, subsenses | T UI (new number, 1.2 becomes 1.1), T CRDT (stays in the word when only its parent moves, goes along in a merge) | Goes along |
| Comment on a meaning, merge, undo, delete, restore | T CRDT, H | Goes along each time |
| Comments, released app | T, H without the flag | Read, answer and resolve; no button to start one on a meaning |
| Refused merge, merge in a fork | T | see "Checks" |

Seen while trying, not from this batch: at 360 px the grab bar of the comments lies over the button "Start a conversation" (longer since #332).
A message lies over the side menu on a phone for its few seconds.
A sync that was stopped after saving and is finished by the next one doesn't tell the number of refused merges of the first (read in the code).

## Checks, at a94646e1f unless said otherwise
- svelte-check 0 errors, lint 0 errors, vitest unit 1881 passed, stories of the home screen and sync 46 passed, i18n:extract leaves no change.
- Pending model changes: none, LexBox and FwLite. OpenAPI schema unchanged. Generated types: a build of FwLiteWeb changed none.
- .NET: FwLiteProjectSync "Refused" and "Comment" 69; LcmCrdt comments, VerifyDbModel, VerifyChangeModels, local sync 55 of 56, the 56th was my new test
  with a wrong expectation (subsenses stay when only their parent moves), corrected and passed; SyncJobResultJson 2; GrammaticalInfoOfWords 22;
  Testing SyncWorker, FwHeadlessClient, InterruptedSwap 68.
- Playwright, Chromium: 371 tests of the touched areas, 369 passed. The 2 red ones (plugins/sandbox "cannot submit a form", "cannot leave its frame")
  hang while the test closes its own server, on claude/everything too: this machine has Node 22, the repository wants 26.
- In the app, own data folder, analytics off: scripted clicks with screenshots, on 360x640, 360x340 and 1200x760, the example project.
- CI started once: Fork FwLite 52721048157, Fork API 52721050777, Fork UI 52721053643 (the last for the button of #357 on the project page).
Not run: the whole .NET suites, all of Playwright, WebKit and Firefox, tests that need Postgres (#344's new one), RandomEditTests, the whole-project
check, the docs build, kind and integration tests, vitest browser project, svelte-check of the lexbox frontend.
