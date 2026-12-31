# reader32: reading claude/lab-batch32-lane2 (03bd5803e). Worktree /root/wt/reader32, branch claude/lab-reader32-lane2. Logs /tmp/run/r32, app /tmp/t32 (ports 5960-5969)

## Own risk list

1. Parents()/Arrange: a sense that vanishes (cycle), a restored parent AFTER its restored subsense, moved in with its parent, KeyNotFound for a parent that FW lost
2. FindPlaces: only for the first diff; pictures/examples/words without subsenses must take the old path (read: places null = the old code, unchanged)
3. Sync killed after half of the CRDT writes: the second first-diff compares the old snapshot again
4. OldPlace: only exact ties
5. Late parts: device killed between exchange and RestoreLateParts
6. OpenNotice: dismissIfBack for things that aren't gone; newer replaces "the only way back" in FieldWorks projects; watch dies with a component; keyboard focus lost when the message goes
7. ReadFileResult NotUploaded: only inside one app (string enum), never on the wire
8. Labels in Activity: vernacular first, the rest of the app shows domains in analysis first

## Done

- #273: "Added ... as a new meaning / Undo" goes after 30 s (test first); pause under keyboard as on #298
- Lab: added-meaning message is part of the one-message rule; a message that is the only way back (FieldWorks project) is only replaced by another such (0912de2bb)
- CI on 03bd5803e: Fork UI ok. Fork FwLite 52923171114 red: "Viewer unit tests", story NotUploadedYet (fake answered NotUploaded before any download; same red on the branch 52923187523). Fixed on claude/media-not-arrived-yet (story only; storybook doesn't run here)
- RandomRestoreInTreesTests.cs (new, lab): 3 devices + FieldWorks, subsenses, deletes, restores, merges, undos, killed syncs, with control. RESTORE_TREE_SEEDS / RESTORE_TREE_MERGES
- Random, no merges: seeds 1-60 (24 steps): nothing lost, 2 examples in their former meaning (moved into a meaning somebody else deleted; known). 1 'failure' = harness (control lacked a sync), fixed.
- App (30 min; 3 windows, 1 as phone, ~550 random UI steps + by hand): server, FieldWorks, replay and all devices the same after each round; every typed text there or in something deleted/merged. Notices right, incl. double presses, tap + Back on the phone, 30 s after a tap.
- Open question: in a FieldWorks project the second deleted word still takes the first one's only message away (58e767266 chose that).
- Plants: /root/wt/r32-plantbin, /tmp/run/r32/plant.py (PLANT=1..6), logs plant*.log
- #309 8ae1f8dfa: 1 fault (text saved while a picture is saved -> "changed while open"), fixed d0ff402d8 (test first), merged.
- #298 e70f0ff2c: added-meaning message there too (the combined branch has that code from #298, not #273).
- claude/activity-names-in-project-order: no fault. Known: it takes vernacular first, the rest of the app shows domains/types in analysis first; differs only when one writing system is in both lists.
- claude/media-not-arrived-yet: ReadFileResult is only between the app's own two halves (string enum); the server never sees it. An app that is older says "File not found" as before; one that hasn't synced the upload yet says "hasn't arrived yet", true.
- 60 more without merges (201-250): nothing lost, seed 235: Ben restored the word without knowing Ann's move of a meaning out of it: his later restore wins. 60 with merges (101-160): nothing lost; seed 150 'failed' because another test run cleaned the shared folder (rerun it).
- UI tests in chromium: 80, the 4 that failed did at page load under load 20; pass alone.
- Final random runs on f51d7bef5: 401-425 with merges and 301-325 without: 0 lost, 0 failed.
- Plants: 1,2 (SenseTree) noticed by the sync tests, 5 by SenseTreeTests, 3 (OldPlace) and 4 (no move after a restore) by PartRestoreTests; 6 (restoredSenses in RestoreLateParts) changes nothing, by reading: the sense exists again, so its entry is found anyway. The line could go.
- PORTS: UI tests failed 35 of 35 once at load 28 (5 s limit for the list); pass at load 17, as on batch32.
- FINAL: lab head f51d7bef5, pushed. PR heads: #273 af15908d1, #298 e70f0ff2c, #309 d0ff402d8, claude/media-not-arrived-yet 49f4bfee8. No CI started by hand.
