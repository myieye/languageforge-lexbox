# mixed32 (started 09:22). Worktree /root/wt/mixed32, branch claude/lab-mixed-builds-32. Everything else in /tmp/run/m32

- Worktrees: /root/wt/m32-{rel=e0dd571c7, mid=38505400b, new=f51d7bef5} (harness), m32-143 (= PR #144 claude/restore-entry-screens)
- Harness: /tmp/run/m32/src (Program.cs, Edits.cs), run/ (scen.py = named scenarios with expectations, randomly.py). Postgres port 5491, servers 5611 rel, 5612/5613 new. SRV=new+ = setting of #389 on
- DECISION done: 58e767266 belongs to PR #144, fixed there 5934ad4ae, merged into lab 8aa79e8cb. Conflict solved in lab: with #298's OpenNotice + messages that move away from dialogs, spreading has to wait a frame (else sonner measures wrongly)
- Whole-project check merged (ba5219dc2), log m32/wp-run.log, trx m32/wp.trx
- Scenarios, setting off (run/scen.log): 21 of 22 ok at once; example_late_edits is a gap of the harness's FieldWorks reader (reference and translation weren't read)
- 10:19 harness flaw found and fixed: devices that were copies of one download shared a client id, so everything before that ran wrongly (one false "device can't sync"). Now one download per device (run/devs.py). Also FieldWorks moves inside one list must use MoveOwnSeq (else sense twice in the file, false crash in MergedEntries.Find)
- The whole-project check crashed once from memory (OOM, my own load), rest runs in wp-run2.log with 2 threads; needs a machine slot, others hold them for long

## State after the restart at 10:28 UTC

- Pushed: PR #144 5934ad4ae; lab 622290ba3 (merge of f51d7bef5 + whole-project check + #144). Nothing uncommitted
- Restarted: postgres (5491), servers 5611-5614, whole-project check (wp-run3.sh: skips what passed in wp-run.log / wp-run2.log; 15 + 13 passed, 1 red = the known CombinedMeanings_UndoneAfterTheSync, then RandomEditTests)
- With the fixed harness: scen-off.log 21 of 22 ok so far (two_restore, fw_merge_restored, restore_vs_fw_move to redo). To run: scen2 off, scen + scen2 with #389 on (SRV=new+), randomly.py from 301 (SV=new3)
- LEAD: random seed 304 (work/keep304): FwHeadless crashes in KeepMsasWithinTheirEntries (MorphoSyntaxExtensions.cs:133), a word owns a grammatical info object that isn't in the file. Subsense moved to another word in FieldWorks, that parent deleted. Being checked whether our sync or the harness's own liblcm edit made it
- 11:00: scenarios with the setting off: 28 of 29 as expected; on: the same. The one: `links`: an old app removed a link while the word was deleted and restored elsewhere -> the link is back (same rule as documented in the FAQ for meanings and examples, links aren't named there)
- Seed 304 explained: liblcm alone. A meaning moved to another word by raw liblcm leaves its grammatical info in the old word; deleting it there leaves a dangling entry in the old word's list. FieldWorks' own library then can't delete that word either; our sync stops with the same exception (scen3.py). Harness now moves the info as our own bridge does
- Random, fixed harness: 501-513 with check of restores: 4 flagged = restore of something the device didn't know was deleted (no-op), 1 = known loop of links that needs a second sync
- 11:20 random runs stopped: see results in lab/mixed-builds-32; all explained (517x no-op restores; 703, 717: restored into a word whose deletion hadn't arrived, goes with it as designed; 513, 537 loops of links). Only the whole-project run is still open (wp-run3.sh, then RandomEditTests in wp-run3b.log)
- 12:00 whole project: 62 of 71 done, only the known red; host killed for memory again; the last 9 run in wp-run4.sh

## FINAL 12:20

- Whole project: 71 + 3 random = 74 tests, 72 pass. Red: the two known CombinedMeanings_UndoneAfterTheSync (WholeProjectUndoTests, WholeProjectReversalLinkTests). In the second, a reversal entry that already named the other meaning names it twice after the undo; the wording of the asked-for exception doesn't mention that. No expectation changed. Run in 5 parts because the test host was killed for memory twice
- Results: lab/mixed-builds-32 on the lab branch
- Open: #302/#380/#406/#298 don't have the #144 change yet; lab 8aa79e8cb has the solved conflicts
