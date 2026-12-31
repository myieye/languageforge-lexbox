# batch30-lane2: claude/lab-batch30-lane2, from lab-batch29-lane2 516e0e86b

- Merge of lab-batch29 cf71a9d75: be7d154ad, no conflicts. Every line of the 12 files both changed counted against both parents and the virtual base (git merge-tree of the two merge bases): nothing doubled or lost. Model versions the same on both sides; lane 1 has no migration; EF: no pending changes; generated types fresh; i18n:extract no diff.
- #396 58a519860: title of an open word. Boxes in em do NOT grow with text-size-adjust, `ch` and `lh` do. The actions wrap below 6ch.
  "One letter" happens only in the combined app (step buttons of #162). On develop: 208 px at 360/200%. So the test on #396 uses 320 px + read-only; the lab branch has one more at 390 with the step buttons.
- #397 99f5c5feb (merged into #398 e7874fe8e): names of emptiness filters wrap; typed text is still cut short on one line. At 1280 the default list was too narrow for the longest name even at normal size, it now takes two lines.
- Already broken before the merge: What's new headline of 82 characters (limit 75). Shortened.
- CI of the old commit 516e0e86b: Fork UI green; Fork FwLite red. Causes: the headline (fixed); renamed-list-items in both browsers (fixed, below); restore-version:170 WebKit (lane 1's test change is meant to fix it); drafts "keeps the last state" WebKit (NOT looked into, lane 1's own run 52866123501 has it too). Flaky: new-entry-duplicates, focus-after-delete.
- The preview (#395) showed the old name of a renamed semantic domain. Same text as claude/lab-reader29 a4979e910, so both merge. My first commit ee085609a named #156 wrongly.
