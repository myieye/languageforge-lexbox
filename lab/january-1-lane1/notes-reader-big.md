# reader-big (04:14 to 04:55 UTC, January 1)
Branch claude/lab-bigproject, with claude/lab-batch36 (99a9c3559) merged.
- 9f6d20bc9 and 44faf7493 are the same cure (HideUntilFinished). Kept once, both sets of tests. Added 417677034: the marker is held open, because a second running app deleted the files of the first; the import from FieldWorks is hidden too; an empty project an old version left is filled from its folder (a sync refuses it: no first commit).
- Nearby sync never creates a project, and the sample goes through the template, which was hidden already.
- List order: servers, two devices, a third one from a folder, replay: equal with the order of every list. Only the FieldWorks file differs: complex form types and morph types (its own order; here by name and by kind) and the semantic domains of one meaning (an unordered set there, here the order they were added in).
- A test with everything added on two devices offline found views and variant types in order of arrival. The viewer sorts them by name, so only equal names could swap. Fixed for those, plugins and custom fields: 2824f0e26.
- Planted bugs: 11. No test for a race of microseconds in HoldMarker; ApplyCommentReadStatus in Download makes no difference (a download marks nothing).
- On no pull request: e5f4682dd, 2824f0e26, f8850c03f (text while opening from a folder).
- Not tried: Windows (delete an open marker), the new text in a browser.
