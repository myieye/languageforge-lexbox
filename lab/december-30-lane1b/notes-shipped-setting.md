# notes-shipped-setting (start 00:13 UTC Dec 31)
Worktree /home/user/wt/shipped made by me (was missing), branch claude/lab-shipped-setting from cf71a9d75.
State 01:06 UTC (branch claude/lab-shipped-setting, 427d76f83 not pushed since 2257acf96):
- 1: setting off is the default in SyncChecks (RepeatedMerges, env SYNC_CHECKS_REPEAT_MERGES=1 turns it on), merge tests have a case with it on. CI run 52871423960 (at 2257acf96): faults job green with it off. Locally 22+ KilledMergeScenarios green with it off.
- 2: TRUE and a real fault. 32 of 96 small cases (all where the move arrives after the restore and no repair came before the sync): FieldWorks' meaning/example is deleted, then recreated or lost. Fixed: FwHeadless brings back late parts itself (EntryRestoreService.RestoreEverybodysLateParts). On #143 as db9f50fca (red without, 4 of 4; 19 of 19 RestoreEntrySync green), and on the lab branch with the table.
- 3: with MoreToCome 0 the last arm was bit-for-bit develop's; a merge artefact (#370 + #383) only. Literal put back + 100,000 generated cases. VersionRestoreService: true fault, a picture brought back could get a taken position (red test). Exists only where #302 and #370 meet (combined branch).
02:20 UTC, final state. Branch claude/lab-shipped-setting 23ac6ed86. Pushed to #143: db9f50fca (branches above it, #144 #302 #325 #231 #380, don't have it yet).
Setting off, CI run 52871423960: all fault scenarios, all replays but one, the table of both sides (5 timings, a 16th of the pairs), LcmCrdt and FwLiteProjectSync green. Red and explained:
- 2 footprint tests named the stored Merge change: now both ways, with moves and a delete when off.
- Replay f84968209677 backwards: FwLite has moves and a delete, so an OLDER FLEx copy loses a pronunciation, media, grammatical info. No server syncs a merge back to a project without it. Off runs forward only now, on runs both directions.
- BothSidesMerged_AndLiteUndoesItsMerge: with it off the word that both sides merged stays as an empty word (14 of 17 stops fail for it, the others stop before). Nothing lost; follows from "it is kept and created again". Runs with it on, as before. PROPOSAL: note it as a limit of #389, or run it off with "B()" expected.
- Recovery seed 4 (off only): c61. A FieldWorks custom text that the server had merged but couldn't send to Lexbox, then a newer text in Lite. The newer one wins with the setting on AND off (test ATextFromFieldWorksThatLexboxDoesntHaveYet..., both green). Test's own rule doesn't know this state. PROPOSAL: /tmp/run/shipped-proposal-oracle.patch (_lexboxIsBehind). Not committed, so NothingIsLost stays red with seed 4.
- CustomTextsOfConcurrentMerges: undo in Lite of a FieldWorks merge can't work while off (known). Those cases run only with it on.
CI running: 52882436146 (branch), 52882438779 (claude/lab-shipped-seeds, never merge: recovery 100-139, random merges 2-13, all pairs for 3 timings, off).
SwapSync/SenseParent/RandomTree fixtures are off now too; the local run was cut off by the time limit, CI has to say.
Local full pairs run failed at the start with "no default writing system" after 25 min under load; not explained, CI runs it again.
