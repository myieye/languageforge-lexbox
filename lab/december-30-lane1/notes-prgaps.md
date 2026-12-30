# Gaps of the pull requests (helper prgaps)

Scripts in /tmp/run/gap: only.txt (commits only in #149/batch 25), cover.py -> cover.txt (which pull request has the lines), miss.py COMMIT REV.
Task 1 to place: 704b23033->#288 (fix + MergeBesideUndo test; random tree test needs #308), 7948ec51d->#320, bc5607d4b->#344, abbb2d4fa->#329 and #331,
141461ab1+f2cef4176->#304, a05bb7f70/b703c7bd6/72b7f45c1/006c7425f/492a6eec4 (develop parts)->#264, media parts ->#222
Done 1: 288 f82a28fc4 (fix + new test, up to 293 319 342 298 362 357), 320 9a8e1a68c+c8bf5691d, 344 237a16dae, 264 c97861bb5, 304 eda7bb095 (up to 309 363), 131 a8c117060.
Stay combined: random tree test and upgrade test of 704b23033 (#288+#308; helper OlderApp only from #304 on), 492a/9a9c/6bc7 media tests with custom fields (#222 with #197?), rest already on their branch.
2: claude/add-words-needs = #197+#133+#251+#193+#174 merged; claude/add-words on top. BEWARE: playwright without FwLite__DevAssetsPort uses another helper's server on 5173.
2 done: #365 (claude/add-words 9b65e2c43 on claude/add-words-needs), CI started by hand (run list by branch). #316's body still to be changed: replaced by #365.
1 more: 222 36e0a9df1 (up 314 303 321 325); 242 gets the words-without-text test.
5: 195 -> base #285, merge 00105b1c5, 36 Playwright green. 226 -> #284, merge 7d05b4476 local in wt/g-226, tests t226*.log, then push and change base.
6: /tmp/run/gap/rows.py [--write] [L12 ...] ; backups in gap/backup.
3: wt/g-305 changes: empty first form skipped, 2 tests; mutations m305.out
FINAL 11:35: all six points done. Not in batch 25, for the next one: 288 f82a28fc4 (up to 293 298 319 342 357 362), 305 249858f7f, 320, 344, 264, 304 (309 363), 131, 222 (314 303 325), 242, 226 7d05b4476, 195 00105b1c5. #365 replaces #316 (keep #316 in #149).
In #149 #226 and #344's test have their own versions: keep those of the combined branch there.
321 not merged up with 303: snapshot conflict of the EF model from before (LcmCrdtDbContextModelSnapshot), only a test is missing there.
Lane 2: 355 applies on claude/add-words without a conflict; 349 but for duplicates-service.svelte.ts (duplicates page); 332 on develop: 61 files fit, 27 conflict, 37 are of other pull requests.
Tools: branch claude/lab-pr-gaps lab-notes/pr-gaps; rows.py after each push to claude/everything.
Open: CI of 365 and 195 started, not read; WebKit and real app for 365 not run.
