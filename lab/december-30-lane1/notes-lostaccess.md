# Lost access notice

State: branch claude/lost-access-notice on #166 (0c1c900e7), worktree /home/user/wt/lost.

## Survey

- True today: a refused sync shows "Sync failed", nothing says why. No open pull request or branch does this; #166 leaves the role alone when the project isn't listed.
- FW Lite can't tell "removed" from "deleted" with what the server offers it, so one state "no access" and one text naming both. No new endpoint.

## Decisions

- Only a refused download starts the check. The app then renews the login and asks again; only if the server still refuses the project AND gives the same login its project list without this project is it "no access".
- Anything unclear stays "Sync failed". Login no longer valid: "Not logged in".
- Added again: the refused sync is repeated once with the renewed login, so it works at the first try.
- The project stays editable, nothing is deleted. Role stays.
- Chip "Not syncing" beside Read-only, and the block in the Sync dialog. No modal, no toast.

## What could go wrong (first list)

1 server error/offline during the check says "no access" 2 old login says so 3 login refused altogether says so 4 list fails to load says so 5 a viewer sees it 6 unsent edits get lost or marked as sent 7 role changes / read-only 8 added again: does not go on 9 endless retry 10 first upload or download leaves an empty or bound project 11 org admin without direct membership 12 status flickers red on every edit 13 text claims "removed" 14 chip shows when offline / logged out 15 chip hides the word on a phone 16 stale notice after a later success 17 manual check shows an error dialog

## Built (12c4e2492)

SyncStatus.NoAccess, LexboxProjectService.CheckProjectAccess, one retry in SyncService, NoAccessMessage and NoAccessChip, docs, 41 sync service tests, 4 Playwright tests, 1 dialog test.
Mistakes planted: six in .NET (list not looked at; login renewal ignored; no retry; "Sync failed" first; expired login; empty project after a refused download) and two in the screens (chip for every failed state; notification beside the notice). All noticed; the chip and notification tests were too quick on the phone size at first and were made stricter.

## Open

- After a restart without a connection it says "Offline": the answer isn't stored.
- The home screen says nothing about it.

## State at hand-back

#348 (draft, on #166) at 12c4e2492, unsubscribed. claude/lab-lost-access-on-everything at 19fecb37b, on claude/lab-batch24 eea94fc08. CI (Fork FwLite) started by hand on the branch, not read.
Clashes solved: sync guide, EntryView imports, SyncMethodList (no server text), catalogs, one dialog test's arguments.
On the combined branch one existing sidebar dot test failed once while a build was running, then passed 4 of 4.
