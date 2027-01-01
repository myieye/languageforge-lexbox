# r2c (January 1, 18:03 UTC on)
- Worktrees r2c (branch r2c = claude/lab-release2-together), r2c-b41 (= claude/lab-batch41), r2c-391 (= claude/keep-typed-texts-in-merges), r2c-rehearsal (= claude/lab-release2-rehearsal). All pushed, can be deleted.
- Release 2 has now: reader41's branch (#408 and late parts), #369, lane 2's three fixes. 3ac4ee884 left out (#338 is out).
- Which test runs the late parts as production does: only MergeInForkTests (real SyncWorker, fork, commits back). It had one late meaning with 8 crash points. New there: everything late at once (meaning, custom text, example, translation, note, complex form), written before or after the merge was synced; and after an admin regenerated the snapshot. NewInMergedTests has no fork.
- Fault found: late meanings and examples came in the order of their ids. Cured in release 2, lab-batch41, #391.
- Not tested before, works: what is written after the merge was synced (deleted at once when it arrives).
- Planted: no copy of the record in SyncWorker (9 tests fail), none in MergeRoutes (not noticed by 144 tests, has a test now), a merged word that is merged again isn't followed (1 test fails).
- Rehearsal step: editMergedIn in edits.ts; three times (release 1, develop, new app), the last one writes after the merge was synced. Tried locally against one app, without a cluster.
- b41-*.md are ready: desc.py 41 40 fceddef9a b26e609ba b41-ci.md, tried on the live text of #149. Fill CI_RESULT_KIND in b41-ci.md first.
