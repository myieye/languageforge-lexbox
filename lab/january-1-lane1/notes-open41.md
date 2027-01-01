# open41 (January 1, 14:00 to about 15:05 UTC)
Worktree /home/user/wt/open41 (local branch open41, pushed to claude/lab-tryout39), /home/user/wt/open41-pr for pull request branches.
- Topic: lasts 12 hours now, kept per project and person; one chosen before signing in is kept.
- The missing note on Restore (point 6) was the lab: /api/test/.../lab-http didn't send the sync event. Real SyncService does. Fixed in TestRoutes.cs, seen in the app.
- Undone merge: SubmitCreateSense and SubmitCreateExampleSentence name the merged parent (Merges.ParentToName). Limits: pictures, and a meaning that FieldWorks moved into the merged word.
- One link closes a circle: liblcm refuses it too. ADR 0005 chose dropping the later one. Activity says so now.
- Browse rows of recorded words already have a play button; an entry has no creation date, so nothing was added.
- Vite keeps stale modules after a branch switch in the same worktree: restart it with --force.
