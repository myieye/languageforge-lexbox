# oldversion (claude/restore-version, on claude/restore-entry-screens = #144)
Worktree /home/user/wt/oldversion. Scripts: /tmp/run/oldversion-t.sh <proj> <filter>, /tmp/run/oldversion-pw.sh oldversion 5493 <test>.
Design: one button in the History dialog footer -> review (now -> restored) in the same dialog -> Restore. Whole version of the one object, own fields only.
Backend: LcmCrdt/VersionRestoreService.cs. GetVersionRestore (plan) + RestoreVersion(currentSnapshotId) false when stale.
Target rule: version after the change, unless all that change did still stands or it only emptied something -> version before it.
PR 302 (draft, base claude/restore-entry-screens). Head 51366e3cd. Trial merge: claude/lab-restore-version-on-everything c8eeb68d3 (tests green there).
Planted bugs: 9, all noticed (spelling one only after a new test). Screenshots /tmp/run/oldversion-shots.
Open: independent risk review, users' test of the two labels, tick boxes per field if people miss it.
head 456df0402 lab b708fe8cd; Devin done, final CI running
final head 35ad6c62f
