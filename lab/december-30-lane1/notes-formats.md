# formats audit

- worktree /home/user/wt/formats, branch claude/lab-formats from lab-batch24-final ed81b7891
- inventory done by reading; tests being added in LcmCrdt.Tests/Changes/StoredFormatAuditTests.cs
- done: README lab-notes/formats/README.md, tests StoredFormatAuditTests (98 theory cases + verified file), ReviewMarkAndSenseParentUpgradeTests (2). All green locally, filtered run only.
- result: nothing must change. Worth changing: D1 review mark removal by null, R1 parent change names, R7 id recipes, R3 custom- key, D2 rule, release order of versions.
- open: lane 3 not merged here; its verified file for WhatAMissingMemberCountsAs must be accepted on merge. No PR opened. CI not run.
