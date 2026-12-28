# Notes: behave like LibLCM

- PR #287, branch claude/senses-without-pos-get-msa (585371cc1), on claude/moved-sense-keeps-form (#243).
- Combined branch: merge claude/senses-without-pos-get-msa-in-everything (dc26601c), which has the sync checks' new expectations. CI run 52342582364 on it was started by hand; read its "Sync checks" job. The run before (52337362160, 126be4f1) failed 28 sync checks, all for missing expectations, and LcmCrdt.Tests CommentTests.MarkAllCommentsRead_LeavesACommentThatArrivesMeanwhile (no code of this change; cause not looked into). Both simulator jobs passed there.
- Of the 28, 15 pass locally after the fix. The other 13 were not rerun locally: LateEditsTests.SentByTheOldApp and SentWithNewerEdits, the replay pair.
- ReplayKnownFailures still lists 6ec6a25d6087 for MoStemMsa.PartOfSpeech. That pair isn't in a normal run, so it may be out of date.
- Triage: lcm-triage.md. Probe for components: lcm-probe.cs.txt.
