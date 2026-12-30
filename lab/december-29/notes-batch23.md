# batch23 notes; start 23:09 UTC Dec 29
Worktree /home/user/wt/b23, branch claude/lab-batch23 from a0a90468d. Scripts /tmp/run/b23 (t.sh tests, pw.sh Playwright port 5541, remig.sh migration, po.py locales merge, accept.sh fixtures).
- #314 merged (migration made again, same id, last; model version 5 unchanged; fixtures moved; sena snapshot +2 null props x3, database unchanged).
- #310 merged: found (a) merged meaning = row lost its word -> CrdtReversalEntryApi follows merges on reading, tests; (b) language choice with an open word went back in history (clash with #162) -> MasterDetailView.clear().
- #308 merging: model version 8, migration 20261229233000_AddParentSenseId (made again, last), parent change counts for the reviewed mark, dictionary links use the position while the number shown is 1.1. New sync tests: merging in FW Lite and FieldWorks with subsenses. ReferencesTests needed a reason for CustomFieldDefinition.ListId (#314 x #299).
- vitest unit 1678 ok, subsenses.test.ts 4 ok, reversal 19 ok.
- All merged at f5bace915 (also lab-two-devices-e2e fde561459). #320 x #288: a change from before a merge made here is announced for the remaining word too. CI started by hand. sena-3 renewed (8 parents).
- Local: LcmCrdt 730+82 tests, sync 86 -> all green after fixes, vitest unit 1678, Playwright 125 (review, merge, links...), reversal 19, subsenses 4.
NEXT: real app, FwData reversal tests, description text (/tmp/run/b23-desc.py, b23-section.md, b23-changed.md, b23-308.txt).
- 00:35 UTC: head f2169b906 (one more UI test). App tried: scripts in /tmp/run/b23-app (start.sh, stop.sh, sync.sh, t1-t3.mjs). Description: b23-desc.py + b23-section.md, b23-changed.md, b23-308.txt (head of #308).
- lab-two-devices-e2e's history has b02a910dd, see notes-twodevices "Private".
- Now on claude/lab-batch23-b, head 0be9e8a7f (clean line without b02a910dd). Never merge the old claude/lab-batch23. CI: API 52642093115 green (f5bace915), FwLite 52645620617 and Fork everything 52645623211 queued at 0be9e8a7f.
- Every test project compiles (FwLiteShared.Tests didn't at first: #314's arguments).
- SyncChecks FullEntry/Sense/Upgrade/NoEdit run locally: /tmp/run/b23/r9.txt.
