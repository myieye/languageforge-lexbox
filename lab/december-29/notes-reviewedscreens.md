# reviewedscreens notes; start 15:28 UTC Dec 29
- Worktree /home/user/wt/reviewed, branch claude/reviewed-mark-screens = claude/reviewed-mark + claude/list-state merged.
## Decisions (ux-expert skill, run 15:40, then fitted to the owner's decision)
- Discovery: until the project has a mark, the only trace is "Mark reviewed" in the open word's menu (editors, managers) and the docs. With the first mark the status line on the word, the "to review" filter with its number and the signs in the list appear, for the whole team, because marks sync. No setting (needs somebody who finds it, and new synced state), no always visible button.
- Once on, stays on until the project is closed, so undoing the first mark doesn't pull the controls away.
- Signs only for reviewed and changed since, never for "not reviewed" (it would sit on every row).
- The skill advised against the number and against going on by itself. The owner's design has both: number only while in use; going on only while the "to review" filter is on, with a strip that names the word and has Undo.
- Row menus don't offer it: a row shows only part of the word.
## What could break -> test (V = vitest, P = Playwright, C = C#, R = real app)
1 Word changes by sync between loading and click: the other's change counts as seen. P: change under the open word, click at once -> not marked, notice.
2 `seen` newer than the text on screen (review fetched alone). V/P: one call gives both, installed together.
3 Own edit typed, then Mark: word is stale at once by the own edit. P: type, press Mark without leaving the field -> reviewed.
4 Own edit + a foreign change arrive in the same refetch: must not be marked unseen. V.
5 Double click or held Enter marks the next word unseen. P.
6 Slow answer: word switched meanwhile, mark must go to the word it was pressed on; button off while the next loads. V/P.
7 Mark fails: state unchanged, button usable, error shown. P.
8 Answers out of order: older pair installed over newer. V.
9 Undo from the strip after going on: right word. P.
10 Last word: stays, says all reviewed. First words left after the end of the list: goes there. P.
11 Filter: hidden count, "add to dictionary", more results, saved state, chip, reset, focus: forget needsReview. V/P.
12 Teams that don't review see a change. P: no trace without marks except the menu item.
13 Viewer/commenter can set marks. P by role. FieldWorks project shows a trace or calls the API (throws). P with the feature off + R.
14 Reviews switched on by a sync while the app is open. P.
15 Row signs: stale after change, asked per row, slow on big project. V + R measured.
16 Opening a word gets slower for all teams. R measured.
17 Deleted word marked. P.
18 Phone: header too full, strip covers. P screenshot at 360.
19 Screen reader: state said after an action only; signs have text. P.
## STATE when paused (weekly quota)
- Pushed: 2ecb12ed9 on claude/reviewed-mark-screens. No PR yet.
- Built: HasReviewMarks (C#, new API; test result in /tmp/run/rs-t.log, check it), project/review/* (OpenWordReview = the rule for what was seen, ReviewBar, ToReviewBadge, ReviewSign(s), ReviewsInUse), wiring in browse/*, demo-reviews.ts.
- Ran: vitest src/project/review 25 passed (before two small changes: settle(), lint fixes: run again); merge tests in LcmCrdt.Tests 73 passed; svelte-check/eslint last output not seen.
- Playwright tests/ui/review.test.ts: only the first 2 passed, stopped by the pause; the others never ran.
- Scripts: /tmp/run/rs-pw.sh <file> (port 5533, uses the uncommitted tests/ui/b22.config.ts: never commit), /tmp/run/rs-b.sh (types + C# tests), /tmp/run/keep/rv.sh, trailer /tmp/run/rs-trailer.
## NEXT
1 svelte-check, eslint, vitest, then rs-pw.sh review.test.ts, list-state, entries-list, filters; look at /tmp/rs-pw-shots.
2 vitest for list-query needsReview and ReviewSigns; saved filter after a reload; right-to-left names.
3 i18n extract with translator comments in en.po; docs/site page + index; screenshots.
4 Merge claude/reviewed-mark (reviewer may have pushed), draft PR stacked on #304, unsubscribe at once.
5 Real app: two devices, FieldWorks sync, FieldWorks project; measure opening a word and getEntryReviews for 50 rows on a big project (all teams pay for getEntryWithReview).
6 claude/lab-reviewed-on-everything (see notes-reviewedbuild).
