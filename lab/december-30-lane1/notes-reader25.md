# notes-reader25 (start 10:31)

Risk list before tests: R1 ties; R2 weights; R3 id missing in ordered -> KeyNotFound; R4 stale order/list not in stored order; R5 many moves; R6 halving >50 moves between two that stay runs out of double precision; R7 late offline reorder of subsenses lost since sync moves them now; R8 dry run; R9 loops in Parents; R10 moved between read and move; R11 sena-3 first sync 0; R12 second sync empty

- FAULT 1 (fixed, combined): ReorderSenses halves the gap per sense; >~50 subsenses run out of double precision and share positions (test 60 and 120 failed first). Bisects now, and senses with a shared position are just not in the chain.
- sim (/tmp/run/rd25/sim.py): 11968 cases, late move vs on time: plain wrong top order 483, weighted 0; subsense order wrong plain 445, weighted 1107.
- 12 expectations read one by one: each is #308's rule.
- lost lines (rd25/lost2.py: every merge, lines in a parent, not in a base, not in result): only fwdataChanges += merged.Changes; the rest replaced on purpose.
- views/first start/default read: no fault.
- FAULT 2 (tests, fixed): #346's question above the list leaves 4 rows, so E2E tests with two devices timed out in waitFor (> 5 rows). Device closes it on first opening. Not run (needs kind).
- UI mutants (11 in views/first-start): 4 passed vitest: device answer not waited for, custom field read-only lost (tests added), asks though a manager chose (Playwright covers), view without fields read-only (harmless).
- API failure InterruptedSwapTests...(null,null,True): 39+22 repeats alone: always 1/5 then 0/0. Not the global WS store (tested by hand). Now repeating beside the other FwHeadless tests (rd25/zz.sh, zz2.log says which commits). ZzRepeatTests.cs and `internal` SwapInNewForm in the worktree are throwaway, as are the MUT switches.
- Real app, 2 devices + 1 FieldWorks file: question asked by keyboard, 3 openings then quiet; existing user not asked; subsense tree from FieldWorks, a sense with subsenses moved on B, FW takes a subsense out, late offline edits from A: same on all; 240 s soak: 189 texts, 0 wrong, replay same, second sync 0/0; default view: open page keeps, reopened gets it, own choice stays, B's own Lite kept.
- Data mutants so far: 1,2,5,6,7 caught; 4 (parents of a deleted sense) NOT -> SenseTreeTests added.
- #308 e6564f80d: weighted rule + middle first, with ReorderSensesTests, SenseTreeTests, late-move test (fails with the plain rule there). PR text updated. Merge #308 into the lab branch (expect EntrySync: keep ours, same code).
- Data mutants, 12: caught 1,2,3,5,6,7,9,10,11,12; not 4 (SenseTreeTests now), 8 (sense that only FieldWorks has after a refused merge: MergeSyncTests test being run).
- CI 5f0d5495a: sync checks red only for known failures that no longer happen (list taken from f72d946e4); E2E red for the question of #346; API one test (below); kind Integration/HgIntegration/Playwright, UI, simulator green.
- API failure: 45 more repeats beside the other service tests: no mismatch. Diff of batch 25 has nothing that writes for a word without subsenses. Test now prints the newest changes when it fails. Testing now whether the writing system folder that projects share can do it (zg.sh; run with its own XDG_DATA_HOME).
- OPEN, on develop too: DiffOrderable halves the space the same way, so FieldWorks adding >50 senses/examples in a row between two others makes shared positions in the CRDT.
- Mutant 8 changes nothing (a refused word has only FieldWorks' own senses): test written and taken out again.
- Fork API green on the lab branch (52750051382). Fork everything 52750047703 and Fork FwLite 52750098680 queued there.
- OPEN, possible data loss: RandomTreeSyncTests seed 2, histories 252 and 253 (of 250-255; seeds 1 and 3 fine) lose a custom field text. Seen once, on b097aa267. Not compared with the plain rule or 5f0d5495a: no slot free for 50 minutes. Repeat: TREE_SYNC_FIRST=252 TREE_SYNC_HISTORIES=2, filter DisplayName~EverybodyHasTheSame, --logger "console;verbosity=detailed".
- Not run: first/second sena-3 sync and long CRDT random histories with the new ReorderSenses (they waited for a slot).
- END.
