# notes-formats (judge of stored formats) — worktree /home/user/wt/formats, branch claude/lab-stored-formats
- 00-before-testing.md committed+pushed (weights, best cases, predictions P1..P12) in lab-notes/stored-formats/
- Trial side known only from two private summaries: reconstructions only.
- DONE. Commits on claude/lab-stored-formats (pushed): 0e721adc1 prereg, 8746bbcfa tests, next two = reversal/20k tests and results.
- Read: lab-notes/stored-formats/01-results.md (recommendation, evidence, not tested), 02-reconstruction-assumptions.md (A1..A7).
- New tests: LcmCrdt.Tests/StoredFormats/*, FwDataMiniLcmBridge.Tests/StoredFormats/EntryRefShapeTests.cs, FwLiteProjectSync.Tests/StoredFormats/ReversalIndexShapeTests.cs. All green.
- Verdict: custom fields = best of both (fork format + ListId on definition before release + rule: new kind = new map + change type + model version);
  reversal = fork, index entity not needed now (this branch has NO reversal editing/write to FwData, COMPARE.md says otherwise);
  links = fork's links, entry reference added beside later (RefId/Order/show-under flags), grouping NOT recoverable today (4 tests).
- Found: adding one variant/component link takes 23 ms at 20k words (2,000 in 46 s). Not investigated.
- Sena 3 (public sample, /tmp/Sena3Fixture): 3 variant refs (1 target each), 16 complex refs (4 with 2 components, 3 where primary != all components), 2 reversal indexes, 3 custom fields all String.
- Not done: step 5 (second agent attacks), ADRs, any change to product code, no PR opened. Trial's code/upstream issues never read (forbidden here).
- Commit attribution used: Claude Fable 5.2 (the session's own instruction), not the Opus line in brief.md.
