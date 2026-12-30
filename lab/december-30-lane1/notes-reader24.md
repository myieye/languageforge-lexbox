# reader24: started Wed Dec 30 04:49:08 UTC 2026, branch claude/lab-reader24 from eea94fc08, worktree created by me

## My own list, before the author's notes

1. Migrate: waiter in `SELECT pg_advisory_lock` keeps a snapshot -> CREATE INDEX CONCURRENTLY by hand waits for it -> cycle. Command timeout for callers other than StartAsync. CREATE DATABASE race on an empty server. Unlock error hides the real error. Lock lost when connection drops between two migrations.
2. #319 x #243 x newest #288: undo a merge whose info was taken over; merged meaning's info removed although a text uses it.
3. #324 x #316/#331/imports: a read that throws for a partly unreadable word where Add words / import reads all entries; new custom field reads (#321) in FTS index build.
4. #321 x #325/#302/#288: FTS column of custom texts stale after restore, merge, undo, delete of a field definition; migration order in the LcmCrdt snapshot (#321 migration recreated last?).
5. #328/#329 allomorph add x #293 homograph / #243 same form as lexeme form / morph type change #193 (allomorph type follows?); allomorph search index; undo/restore of version (#302) with allomorphs; reviewed mark stale on allomorph edit; activity texts.
6. #331 no-server project x sync status, unsent changes, share link, model versions, default writing systems/morph types/custom fields; reversal index; new project gets complex form/variant types that old change types lack.
7. #323 device language x #327 what's new x #332 labels: missing translations; labels in aria names used by tests; what's new announces features behind a flag or on read-only; new install shows what's new.
8. #336 plugin approval x Back handling / dialogs; pending requests dropped or auto-approved.
9. #311-#317 off: endpoints reachable with the setting off, GraphQL fields leaking, frontend shows button.
10. #193 x #329: morph type change of a word with allomorphs of the old family; #193 x merge.
11. #164 lock x #324 throw while holding semaphores: a failed load leaves the lock held.
12. Generated types, i18n keys lost in merges, history/activity names for new change types; change type registration in one model version list, numbers 7, 8 and later.

## Migrate

Real Postgres 16 on 5433 (/tmp/r24pg, user postgres): all 12 index tests and 3 new ones pass (no database yet and 4 pods, a pod killed while another waits, a failed migration gives the lock back). No fault found. A waiter with its own command timeout would give up, but the only caller sets none. A machine that vanishes without closing its connection keeps the lock until Postgres' keepalive, as EF's own lock did.

## Planted mistakes (12, by a switch): 9 noticed, 3 not, now tested

noticed: grammatical info not given back after move+combine (2 forms), search table without custom texts not refilled, gloss list matching another meaning's custom text, custom filter in the gloss list, custom text in the gloss search, index not refreshed for custom text only, joined text with other deleted meanings, chosen recording. In the viewer: reason why a morph type can't be chosen is only tested as a function.
not noticed -> tests: Allomorphs offered in downloaded projects; adding an allomorph past the save queue; delete warning of a project without a server.

## Fault 1 (fixed): an unreadable word in a text (WfiMorphBundle) stops a sync halfway when a meaning is merged or deleted. FW Lite had the changes by then. Now found before anything changes. Began on #324.

## Upgrade and real app (batch 24 build)

- Project of batch 23 (160 words, subsenses, marks, merges, with its .fwdata): opens, same after a replay, first sync 0/0.
- Project of develop (August format, 1462 words): all rows and texts the same after the upgrade, apart from fuller semantic domains in meanings; the search table is filled again.
- FieldWorks project opened directly: 4 allomorphs added, a word with allomorphs and custom fields merged into another: everything in the file, own headword is an allomorph. Sync brings it to Lite as a merge.
- Lite: search finds custom text, merge with a meaning joined into its parent, sync, undo from History, sync: both words as before; the old headword stays an allomorph in FieldWorks (known).
- FieldWorks joins two meanings with only texts and moves one, while Lite edits both texts: both edits in the joined text, sync settles in one round.
- SMALL: the merge page of a FieldWorks project says the other lexeme form "will be lost", but it stays as an allomorph, which #328 now shows.

## Fault 2 (fixed): servers that start together without a database: one got 42P04 "already exists" and stopped. Seen in the new test (not in every run), 0 of 20 tries after the fix.

## Fault 1 is also on #324 at acabbae25 (deleting; test failed first), merged here.

## Known, not looked into: seed 5 with 8 histories loses 3 meanings (listed before).

## Open: in the Lite view, and in a downloaded project, a stem with allomorphs can still be made bound; only the Classic view of a FieldWorks project says no.

END: head 97ffb7fe9.
