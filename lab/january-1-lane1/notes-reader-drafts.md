# Reader of claude/lab-durable-drafts (January 1, 2027, 03:05 UTC)
- Verdict: yes for batch 36, at eb2506635 (has claude/lab-small36 dc16608e4 and claude/lab-open-faults a1bfbc4c4).
- One mechanism: IndexedDB copy. 46aa4e08c (localStorage on phones) is taken out whole in the merge 99a9c3559.
- Fixed: age counted per list, now per draft; Add meaning/example say that they continue something unfinished.
- Tests added for five planted bugs nobody noticed (same text in two windows, sign-in later, slow database, own window wins, month per draft) and for a comment after a crash.
- comment-on-meaning:65: same failures on the base with a cold dev server; 100 of 100 on both when warm. Not this change.
- Left: crash in front with a dialog open; editing your own comment on two devices, an old draft hides the newer text; restored browser tabs.
- On the pull request branch of #167 the change conflicts in DotnetProjectView (and its test), unsaved-on-device, in-memory-demo-api and EntryEditor.
