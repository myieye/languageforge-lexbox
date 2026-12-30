# notes-batch27 (start 17:21 UTC), worktree /home/user/wt/b27, branch claude/lab-batch27
Base 0f5bfe3a7. Logs in /tmp/run/b27.
- lane3 (bc50944e) lacks 80b6810da and 7a89d82c9 of #385, so claude/lab-late-on-batch26 is really needed.
- lane2 (6fdf4b1a) has #198 73e2bb730 and #309 86df86d9f, solved there.
- One server migration (Postgres, AddManagersMailedAtToProjectLinks, #378). No CRDT migration, model version or change type seen so far.

## Meet here for the first time (written before merging)
1. Late moves (#385, final) x lane 3's half of it, x #308 subsenses, #383 order, #288 merges, #356 whole saves
2. Late moves x replays' list of known failures; #132 x replays
3. Docs + label test (lane 2) x new labels of the merge screen and new word dialog (lane 3)
4. Demo project that filters/ranks like the backend (#386) x lane 3's viewer tests (duplicates, merge, new word, typeahead)
5. Filters' new words/menus (#384) x typing a letter in menus
6. Short label of writing systems x right-to-left fields x new word dialog
7. Short rows (cut definition) x #367 match line x #379 photo/sound x demo ranking
8. Notification offset (merge message above buttons) x comments bar/filters on phone x #360
9. Open-project link with unsaved text (#372) x new word dialog with fewer fields
10. #378 limits x #372 (already together in lane 2); server tests
11. Merge keeps the other lexeme form as allomorph x allomorph docs/#329, x late moves

## State 17:57
- Merged: lab-replays, #132 (nothing new beside replays; conflicts: kept ours), late, lane3 40ef5907b, lane2 6fdf4b1a, #133 ed88ecb63 (own test kept, component as in #347), #167 #185 #277 (nothing new), #388 (its merge doubled two lines in NotificationOutlet without a conflict; taken out).
- #133 (ed88ecb63) and those on it have 2 type errors in sense-removed-unsaved-edit.test.ts:158ff (getEntry returns unknown): Fork UI red there. Fixed here; the branch belongs to another helper, so not pushed there.
- /tmp/run/b27/lost.py compares lines lost in merges: nothing lost.
- New test: LateMoveSyncTests.SubsensesStayWhereFieldWorksHasThem (3 cases).
- #349 is missing from the table of #149: added to b27-rows.
- CRDT: no pending model change.
- Vitest timeouts under load: unsaved-text, duplicate-sets, merge-plan; pass alone.

## 18:11 pushed fd4631181 (= #389 merge as last commit, HEAD^1 = 916873ac4 without it)
- Runs: FwLite 52810006367, API 52810010527, everything 52810014822, UI 52810019056.
- Batch 26 CI (0f5bfe3a7): E2E red because the three two-devices tests expected no refusedMerges in the sync result (#357); the "duplicate custom field" errors come from the retry on the same project. Fixed here. WebKit 4/6: a test of #379 used a finger that only Chromium has; fixed here. Not touched: new-entry-duplicates:66 and photo-and-sound:108 (timing in WebKit, both passed on lane 2's run), list-state:475 (WebKit, lane 2's run), MoveSenseInTextTests.RandomMoves(seed 3) (once; Guids are random).

- 18:34 final 0937bfb64 pushed: RandomMoves(seed 3) test corrected (subsense goes back under its parent, ba600305d). Playwright 134+200+265 green. The CI runs are for fd4631181, so that one test is red there.
