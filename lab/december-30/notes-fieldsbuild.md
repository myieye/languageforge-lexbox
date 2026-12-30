# fieldsbuild notes, start Wed Dec 30 02:59:31 UTC 2026
wt fieldsbuild (view-read-only), fieldsbuild2 (screens)
PRs #340 (storage 162577962), #341 (screens 430c62288), in stack 335. Combined: lab-batch25-lane3 cf2204fac, model version 10 (default view is 9 there).
Real backend: fieldsbuild-r*.cjs + fieldsbuild-lib.cjs + fieldsbuild-web.sh (manager A, editor B, develop build O, update of O, two managers at once) all right.
Pairs: variants, custom fields, subsenses, reviewed mark, morph type: tests. Allomorphs: only FieldWorks projects, which have no custom views. Meaning index: its own page, no view field. Whats new: no headline (default-view one links the same page). Merge/restore/undo: whole words, as specified.
Vite locks the project: second vite refuses while Playwright's runs. A .NET build in the worktree rewrites the TS types -> page reload in running Playwright tests.
done Wed Dec 30 04:11:20 UTC 2026, worktrees removed
