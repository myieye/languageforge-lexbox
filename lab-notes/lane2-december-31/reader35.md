# reader35, started 19:15 UTC Dec 31

Worktrees reader35 (claude/lab-reader35-lane2), r35-407 (detached at #407). Logs /tmp/run/r35.

- batch34 (contains everything) merged into the lab, no conflicts: 9275b6e58. No whole-project check files.

## rowid (measured with a scratch test)

- Commits: TEXT key, no WITHOUT ROWID, so an implicit rowid. VACUUM, VACUUM INTO: same rowids, gaps too. Backup API copies pages. DROP COLUMN migration rewrites in place. No commit is ever deleted except in the copy of SnapshotAtCommit.
- BUT inside one received batch EF inserts by commit Id = random. Only matters when the device's OWN merge comes back in a batch (project file restored from a backup, same ClientId).
- Harmony guarantees (lock + TakeStoredTime): a commit written here is later than all stored before it -> can check whether the merge was written here.
- Worse, no rowid needed: rule lets a text through when there is NO own commit on that word: Cid does the first upload, Ann merged and left out Ben's text -> comes back? (test)

## #407 (19:50)

- FOUND, ordinary use, no odd row order needed: Cid does the FIRST UPLOAD of a team that synced nearby; Ann had merged B into A and left Ben's text out. 06a29aefe: "no own commit on B" counted as "arrived after my own" -> Cid's device put the text back ("chosen; LATE"). Test failed first. Now only the author's own device looks at earlier others' edits (their own merge must be older in arrival).
- Backup restored: order in one batch is random -> text came back; now a merge counts only if it was written here (later than all rows before it, own commits in order of time). Not decidable when the batch has only the merge and that one text, or happens to be in order: then the text can come back beside (not lost, and the person is told).
- Commits 1da5faacf (fix) + lazy order (ordinary sync 20 ms again with 42,000 commits; 600 ms in between). 3 new tests (4 cases): two red before, the old-app one guards.
- Hidden instead (safe side): Cid no longer rescues at a first upload what Ben wrote before the merge's date if Ben's and Ann's own steps were both interrupted.

## #421 (19:50)

- svelte-check: 0 -> 184 warnings in the viewer (163 const, 17 class:, 3 let:, 1 use:), 0 -> 57 in lexbox. Hides others, CI turns them into annotations. Filtered 4 codes by name in both svelte.config.js: 1a1a62b3a. 2 left in lexbox (ProtectedForm: third-party event; JoinFwLiteBetaRequest: export let).
- lexbox frontend: build ok, vitest 87 = 87, svelte-check 324 errors before and after (generated types missing here), eslint clean.

## Later

- 1bfaae866 (#407): the ad-hoc type of SqlQuery<StoredCommit> landed in EF's shared model -> VerifyDbModel failed in CI (run 53031042261). Two queries now. Same in the lab.
- Small histories: all 7,036, 0 gone, table identical to before in all 12 parts (/tmp/run/r35/sh). They ran on 1da5faacf's code; the two later commits only change when and how the order is read. They don't have a case for the changed rule (their devices sync with Lexbox only), the new tests do.
- Chromium: 1,566 in 8 shards: 1-4 at 9275b6e58, 5-8 at c09eb5737/42a74d0b0. Failures: add-words 236/259 (test looks for "Word", fixed in batch34), windows:38 + audio-in-fields:363 need 45 s on the loaded machine, same with 5.60.2; page-accessibility and special-letters pass alone; unsaved-edits:579 = 497396c36 of batch34, fixed in everything 63ee5914a (mine dropped).
- WebKit: 175 pass, 13 skipped, 0 fail (drafts, entry-edit-persists, commit-on-hide, dialog-focus, dialog-stacking, entries-list, list-state, add-meaning-drafts, edit-keeps-its-start). Not run with 5.60.2, as nothing failed.
- New dev-only warning: ownership_invalid_binding for LexiconEditorPrimitive (read-only). Could be silenced by bind: there.
- Svelte 5.63.1 exists (fixes only); not taken.
- Lab head: 87def3f4e = lab-memory + batch34 + everything 63ee5914a + #407 1bfaae866 (by hand, not merged: the lab has another form) + #421 1a1a62b3a.
  PR texts updated 21:35. CI 53037033647 green (#407), 53026388783 green (#421). Worktrees r35-* removed, reader35 at 87def3f4e.
