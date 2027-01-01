# upgrade-rehearsal (started January 1, 03:24 UTC)
- Branch claude/lab-release1-rehearsal (from claude/lab-release1-fixes-kind + the newest claude/lab-release1-fixes). Never merge. Workflow "Fork rehearsal" (fork-rehearsal.yaml): runs on a push whose message has [rehearse], or by dispatch.
- Both versions (images and FW Lite) are built in the job and kept in the Actions cache: rehearsal-old-a4187395bf, rehearsal-new-<hash of backend and viewer source>. Delete them at the end.
- Scenario: frontend/viewer/tests/rehearsal. Goes on after a failed check; artifact "rehearsal" has results.md, all server and client logs, lists of differences.
- lexbox-ui and hgweb stay old: release 1 changes nothing in them.
- Tried locally without a server: comparing, edits, opening an old folder.
