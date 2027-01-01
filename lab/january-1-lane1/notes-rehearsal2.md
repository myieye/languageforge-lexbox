# rehearsal2 (started January 1, 13:11 UTC)
- Branch claude/lab-release2-rehearsal, worktree /home/user/wt/rehearsal2, never to be merged.
- Local runs of FwLiteWeb at 13:17 to 13:22 had analytics on: about 30 launch and error events went to the debug project of Mixpanel. Switched off in tests/rehearsal/client.ts since.
- Builds: wt/rehearsal2-old (release 1), wt/rehearsal2-develop, artifacts in wt/rehearsal2-artifacts*.
- Local checks: untracked frontend/viewer/tests/rehearsal-local.
- Reversal entries: only FieldWorks writes them, FW Lite reads. The edits make them in the .reversal files.
- Found in the real app, in develop too: reading a FieldWorks project over the local REST API (or closing a second window on it) saves the project on dispose; if the app is saving just then, that save fails ("Cannot end task that has not been started"), the app says so and the next typing is merged with the old text ("typed typed plural"). FwDataMiniLcmApi.Dispose -> Save -> Commit. Rare, old, not cured.
- Viewer error while leaving a list on a phone: getScrollOffset of null (EntriesList/ReversalList/ActivityView). Only a log line.
- CI of 693aae47f: 53143045452 and 53143047919 both green, nothing to cure. App run: 6 of 6 (two sizes; folder of release 1, new CRDT, FieldWorks project).
