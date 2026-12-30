# batch27: claude/lab-batch27-lane2 at 6fdf4b1a1
In: small-faults-3 0a783f08b, sharing be38f6c23, everything 0f5bfe3a7, newest #384 a6fb4cb3d, #386 9d300e96f, #349 3e7b24d42.
Clashes: po (union + extract); WsSelect (selected + shortLabel); HistoryView (everything's shownId + the first row's {}); views.md (everything's list, "Save view"); morph-type-filter.test (batch side). No silent wrong merge found by comparing lines of both parents.
Red tests: focus-after-delete:61 = product fault (deleteExample changed a stale meaning after a refresh), e706ff27b. It comes from saving whole words (#133), so not on develop. plugins:153 = the lost click of #336. WebKit long-select on #384 = #139 missing there.
Trap: a .NET build rewrites generated types, vite reloads all pages, running Playwright tests fail.
