# notes-harden399 (start 00:13 UTC Dec 31). Worktree /home/user/wt/harden was missing, created by me.
00:47 Item 2 done on #399 (d9b9c9d4e on local branch h399/save-names-its-start, not pushed yet): both parameters required; tests keep the short form through MiniLcm.Tests/UnconditionalSaves.cs (extension). A wrapper that drops the condition doesn't compile (tried on the notify wrapper: CS7036 twice). A type for edit+condition wasn't needed.
Item 3 done on #399: same-text.fixture.json (53 cases, 56 with custom fields on the combined branch), SameTextFixtureTests.cs + same-text.fixture.test.ts. Planted: no normalising in ReplacedValues: 2 cases red.
Item 1 shown in the app (Playwright, demo): no warning before deletion, half-typed word of one user visible to another. Built: lib/open-project/unsaved-on-device.ts (one list of places), user in stored words / drafts / recordings, HomeView warns, message when a word is neither saved nor kept. Tests: tests/ui/forget-unsaved.test.ts (4), vitest +5.
Note: origin's #399 got e5f45b559 from somebody else at 00:14, not in lab-batch29.
01:51 Pushed: #399 d41502648, #167 1e55703ab, #185, #390, #400, #186, #354 (merged up), #251 76a6b6f06, #365 base/#365/#373 merged up, #374 ca00e21bf, #375 51a1b2435, lab a3c2e4437. CI: 52880025626 (lab), 52880028276 (word-list-only): .NET build red, being fixed. Playwright on the lab: 77 green, then my time limit.
02:20 CI found a fault of mine: Drafts made its map inside a derived value, so a change wasn't shown (edited comment). Fixed + test. Also "using MiniLcm" was missing in some test projects: a global Using now. TurnOnAudioRoleTests didn't build on the add-words stack before me; fixed on its base.
Final heads: #399 937e5963a, #167 7a014f519, #185 1d597c76d, #390 4505b889c, #400 2ea671271, #186 3e104d7b0, #354 eb9a01f51, #251 76a6b6f06, #365 base f2d4732b4, #365 bdcfe7eeb, #373 4fa632590, #374 698504465, #375 8652adf6c, lab ba5eb6f71. CI Fork FwLite: lab 52885227783, #375 52885230271, unread. #316/#349/#355 not touched.

## Decisions for item 1
- Project deleted and downloaded again: everything of it on the device goes with it, whoever it is from (add words, half-typed words, kept recordings, drafts, unsaved edits). Before the deletion the question says that something isn't saved. Deleting happens after the backend deleted the project.
- Another user on the device: each stored thing carries the user id that also signs the commits (ProjectData.LastUserId). Others neither see nor save it; it waits for its owner. Things without a user (older app, or nobody signed in yet) go to the next one who opens the project, who then owns them. So old data is found, but on a shared device it can go to the wrong person once.
- Same code on another server: only one project of a code can be on a device at a time, so the deletion covers it, and user ids differ per server as well.
- Storage full: a word is still saved to the project. If that fails too, a message names it. A recording stays in its open dialog, which asks before it closes (as before).
Not covered: Autosave's own unsaved edits (session storage) aren't kept apart by user: only if the connection is lost, the project is left, somebody else signs in and opens it in the same session. FieldWorks projects can't be deleted in the app. A window that is just saving at the moment of the deletion may store one word again.

## Item 4: somebody else changed the same text
T = checked by an existing test that ran green here, P = tried with a temporary test, C = code only
| Place | Whose text stays | What is said | Checked |
|---|---|---|---|
| Word opened from the list | own | "Your text replaces ..." with copy, below the field | T changed-elsewhere:40, edit-keeps-its-start |
| Custom field there | own | NOTHING. CustomFieldEditor keeps the typing apart, so StompGuard never sees the other text | P |
| Tasks | theirs | own text to copy | T task-changed-elsewhere:55 |
| Edit dialog | theirs | own text to copy | P (own !!mine, stored !!theirs, message) |
| New word dialog | nobody else has it before it is added; typed while it is being added: theirs | own to copy | T add-meaning-to-existing:295, code for the rest |
| Adding words | both, own becomes a word or meaning of its own | shown in the list | T add-words:259, histories in vitest |
| Comments | only the author may change one; own second device: later change wins | nothing | C, CommentTests:281 for the right |
| Caption, dialog reopened with a kept text | theirs | own to copy | T sense-pictures:510 (not run by me) |
| Caption, dialog open meanwhile | own | NOTHING. mergePicture drops the conflict, updatePicture has no condition | P |
Two silent places (custom field, caption) are new findings, not fixed: no code was asked for here.
02:27 DONE. 84 Playwright tests (drafts, forget-unsaved) green on ba5eb6f71.
