# batch33-lane2: worktree /root/wt/batch33, branch claude/lab-batch33-lane2. Logs /tmp/run/b33. PR worktrees /root/wt/b33-407, /root/wt/b33-413

## Done

- Merged onto f51d7bef5: lab-late-merged-on-batch32 15677c81e (no file changed on both sides), then lab-batch32 fc22d76ea (lane 1, contains f51d7bef5; 9 files on both sides: 8 .po + type config). bcaf68946.

## Decisions

- 2a: instr for the TakenAlong query. 2b: ActivityChangeInfo.KeptFrom, computed from MergedHere at that commit (no stored data); only when exactly one was merged there then. Component lib/merge/KeptAfterMergeNote.svelte in Activity list + detail, History, "What changed".
- 4: labels, viewer (from the change) AND backend (ActivityChangeInfoResolver): words + examples vernacular first, everything else analysis first. On #413.
- Small histories: ALL_HISTORIES_PART=1/3 added.

## State 11:15 UTC (container restarted 10:28, all runs before that void)

- 2a: NOT done, because measured: 100,000 commits, 40 interleaved runs, quiet machine, SQLite of the app (3.53.4): json_extract alone 17 ms, with instr in front 25 ms, reading the column alone 15-18 ms. Commit metadata is too short for a prefilter to pay. Same for the undated query (19 / 25). Whole TakeAlong step for one commit: 37-51 ms. Scratch test: /tmp/run/b33/ZzPerfScratch.cs.txt
- #407 773e2ac01 (label, KeptFrom, ALL_HISTORIES_PART), 141 tests + merge-activity UI. #413 7c7217215, 81 tests. Lab bf428fb5a = + lab-reader32 693b35c4e
- Small histories: worker /tmp/run/b33/small.sh, 12 parts, results small-<n>.md, small.done. Test uses new devices every 40 histories (was 400: databases grew, slow). Part 1/12 (587) done: 0 gone only with.

## State 12:10 UTC

- Lab also has claude/everything 7c8ef3323 and lab-review-accessibility 2d980e960. By hand: SubjectPopup.svelte (focus: recording button of everything AND combobox of #412), catalogs, ReviewBar (metadata + writing system order).
- ReviewBar/History/Activity show the label; it is in the name of its row (tested), its icon isn't read.
- [role=table] -> grid in the Tryout scripts t27, t29, t30. e2e page objects: home (download, delete, log out) and project (new word, gloss, menu) run against fakes: work; the home one stays as tests/ui/e2e-page-objects.test.ts. The e2e tests themselves weren't run (kind).
- Fakes of restore-version.test.ts lacked `info`; the label needs it as the real history has it.

### Lab-only fixes of #412: on which pull request

- What's new link colour: on #327, 46adb2629.
- Do NOT apply cleanly, still lab only (patches in /tmp/run/b33/p): badge-list placeholder (#351 or #412), focus after Resolve (CommentPanel, #354), focus after a reply (CommentReplyInput, #354), focus of the row after closing a word on a phone (BrowseView, #343), merge picker: number of results (#298), link picker: number of results and "Copy" in error toasts (develop's code, so #412), sync that stops is said once (ProjectSidebar, #156 is not open in the list I got).
- Not tried, they need #412 or several branches: focus after Restore and level 1 heading (EntryView, #406), PartHistories (#380), home screen h1/main/language button (new home screen's branch).

## FINAL 13:05 UTC, head 8966b5c2e

- Everything of step 5 on this tree: svelte-check 0, eslint 0, vitest all, 241 Chromium tests (merge, activity, restore, review, home, screen reader, tasks, what's new, comments), FwLiteShared 118, LcmCrdt 474 + 334, FwLiteProjectSync 1112, EF no pending changes (LcmCrdt), generated types unchanged by the build. (.NET ran at 003c48cf8; after it no C# changed.)
- Small histories: 7,036 of 7,036, 0 texts gone only with it, devices equal, no second write. Tables small-*.md, sum.py
- #144 also merged up into #302 99202cf2f, #380 39fc9c7da, #406 2eba8adb5. NOT into #298: it doesn't contain #144 at all, merging would bring the whole restore feature (30 conflicts). Whoever merges both takes open-notice.ts + notifications from the lab.
- From lab-mixed-builds-32 only the product changes (8aa79e8cb without .bak files); its whole-project check has two tests that are red on purpose.
- Not run: LexBox backend checks, e2e/kind, WebKit, storybook, whole suites, real screen reader.
- CI of the pull requests: #302, #406, #327, #413 green. #380 39fc9c7da: run 52964242993 red, WebKit only, both twice: restore-entry:282 "several deleted words on a desktop" (#144's new test: an unexpected value and a click time-out) and restore-version:151 "slow history". The same code is green on #302 and #406. Failed job started again at 13:06, result not seen. #407 773e2ac01: only "platforms" (skipped) ran; Fork FwLite not started.
- PR bodies updated: #327, #302, #380, #406, #407, #413.
