# notes-batch33 (start 12:03 UTC, December 31). Worktree /home/user/wt/batch33, branch claude/lab-batch33
## Part 1: what could break (own list, written before their notes were compared)
A user: 1 edit made by nobody, then sign in; 2 edits in an open page while another signs in; 3 merged into another user's waiting edit; 4 last user of the project is somebody else while one works without an account; 5 event older than the snapshot; 6 deletion/new copy; 7 edit that a closing page leaves; 8 drafts, audio, added words use the same value
B autosave: 1 message said on a closing page; 2 message of #recover; 3 dropped part; 4 page brought back; 5 answers after the page closed; 6 two refused, one load failing
C plugin: second operation on the same text, on another one, somebody else between, removed parts
D deletion: window closed, app killed, server goes on, deletion fails, project opened again
## Found and fixed
- #417 7dd (2 commits): a message of a REDO (and of a dropped part) was not left to the next page; a message said while the page closes neither. 16 to 28 of 60,000 random histories. Random test of the combined branch now closes the page like a browser (pagehide, calls fail, page brought back). 360,000 histories clean, seeds 1, 1M, 2M, 3M.
- #399: second operation of a plugin's batch on the same text: starts from what the first one made (applyEdit, own wins); somebody else's change between them is still refused.
- #167: note in localStorage before a deletion; whoever lists the projects next without it does the forgetting; opening the project or a failed deletion takes the note back. Playwright test: window closed during the deletion.
- #167: an edit typed by a second user in the same page was joined to the first user's waiting edit, so it belonged to the first. Apart now.
- merged up into #185.
## Open: whose edit
Waiting edits survive only in the web version (connection lost) or a reload in the milliseconds of a save. Lost silently only if: the project's last user is A; P works there without signing in (the edits are A's then, as are P's commits); the connection drops with an edit waiting; P leaves the project before it is back; P signs in as B on the home page; opens the project; closes the tab. Same tab and A again: everything saved. A never signed in: goes to B, right. Expired login, same person: same id, right. Nothing is ever sent as B's that A typed, except from an open page (as known).
Cure would be a message to B ("changes of A wait here") = a decision about privacy, not taken.
## Plants (in batch33): 11
noticed: load failure stays refused, others' edits not stored, left without user, refused behind others not redone, user of the event ignored, sync doesn't announce the user (.NET).
not noticed, tests added: edit relabelled to the current user (#167), left edits kept after the page was brought back (#417), dropped text not kept (combined).
not noticed because the other check does the same: the two isClosing checks in #send.
## Pairs that meet for the first time (part 2)
Q1 #417 x #399 (refused, redone, page closes): random test with a closing page, 360,000 histories; ✓
Q2 #407's message x merged page's notice x autosave: saved before the merge -> only #407's message says where it is; only typed -> only the page's notice (not lost: copy or Undo merge). New Playwright test with both at once ✓. After a reload the next page's autosave message instead of the notice (#417).
   Open: an edit whose answer was lost (connection) and that WAS saved, then merged by a sync before the page is back: autosave calls it not saved, #407 has taken it along. Two voices, no loss.
Q3 #407 x undo: EveryKindOfWork_IsInTheOtherWord_AndInItsOwnAfterAnUndo ✓
Q4 #407 x FwLite sync, snapshot: LateWorkOnMergedSyncTests, SavesAfterMerges ✓
Q5 #407 x #415: a recording taken along has a new path, so it counts as used; read
Q6 #407 x #167 in SyncService (user announced before the sync, late edits after it): SyncServiceTests ✓
Q7 #412 x #416 (list role grid, notice of the allomorph): UI tests
Q8 #412 x deletion/home: forget-unsaved ✓, e2e page objects
Q9 #412 x role=table: no use of it left in tests/, docs or scripts ✓
Q10 #399 batch of a plugin x checks after approval (#336): plugins/ ✓
Q11 #415 x simulator: links without id
Q12 #406/#144 newest (Restore message in FieldWorks projects) x #399/#185: restore tests
## Ran so far (f5b6f8081 and before): .NET 86 shared, 309 CRDT, 71 sync; Playwright 179 of 182 (2 plugins/sandbox: time out in this container before too; "a save that takes long" failed once at load 20, then 9 of 9)

## 13:03 UTC: the machine restarted. All pushed at 41acd043f (batch), b33/167 df3dd223e, b33/399, b33/417 9b7d06aee, b33/185. 72 tests of FwHeadless media passed with an own Postgres (/tmp/run/b33-pg, port 5433) and Mercurial copied into Testing/bin; EF no change; all projects build; 104 FwData tests
## Part 2, after the restart
Lane 3 final at 6af4724f1 (FwLite 52964660982 and API green), merged. Lane 2 at 8966b5c2e merged, NOT final.
No conflict in either; nothing lost (lost.py, only newer forms). Model versions, migrations, Harmony: unchanged.
Merged by hand: plugin-api-adapter.ts (check after the approval + the batch's own changes), HomeView/DotnetProjectView (noted deletion).
Ran: Playwright Chromium 182 of 185 (the three: 30 s timeouts at load 20, first seconds and 7 reloads; rerun below), 72 FwHeadless media tests with own Postgres, 104 FwData, 2 of two FieldWorks users with late work (simulator), all projects build, EF no change.
b33-gen.py lists changed and new heads for b33-rows.md. b33-section.md written.
## State at hand-back (14:07 UTC)
Head 0c1b4beaa, pushed. CI: FwLite 52976066162, API 52976068980, UI 52976072033 (green), everything 52976074640.
Met here: the demo stores only the difference (#399) x tests of #251 with updateEntry(entry, entry): 10 red tests, cured in the tests (they name what they change).
More Playwright: 481 of 481 (30 files in which somebody else edits), 36 of 36, audio-in-fields 33 of 34 (the one runs over 30 s here, at its last step).
FwLiteShared whole project 456. vitest 2,428 of 2,429, the one (duplicate-sets, 5 s limit) passes alone.
## For the last merge
Lane 2 final (lab-reader33-lane2; #144, #302, #380, #406, #407, #412 have newer commits). Then: b33-gen.py for the rows, FINAL commit in b33-changed.md and b33-rows.md, updateEntry(x, x) in new tests (demo), late-edits test in merge-words, i18n extract, generated types, EF.
Dry run: desc.py 33 32 7c8ef3323-or-what-#149-says <final> b33-ci.md (not run)
