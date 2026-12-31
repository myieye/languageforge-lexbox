# notes-open-word (start 06:21 UTC Dec 31). Worktree /home/user/wt/openword, branch claude/lab-open-word-31
## Shape chosen, before coding
Not "refused, then the viewer saves again": the viewer saves when a page closes too, and nobody answers a refusal then. The own text would be gone, although it wins here. Not rare: whoever types over a noted change and closes the window has a start that is older than what is stored.
So the backend does both steps in one call: refused by the rule of #399, it saves again naming what it saw then, and hands back what the entry was. UpdateEntry gets `Entry? onlyIfStill` (like DeleteEntry) instead of a bool, so the second save is a conditional one as well.
## What could break
1 second change between refusal and second save
2 own earlier save still under way, taken for somebody else's
3 rich text (formatting only; compared by text), several writing systems, custom fields, translations, reference
4 word deleted or merged; restore and "Undo merge" save typed text by themselves
5 sense or example that moved to another word: refused for ever if the second look doesn't see it
6 sync as the source instead of a second window
7 undo (backwards edit; formatting taken back; the text typed back to the start)
8 FieldWorks projects beside CRDT; both windows
9 plugins, local web API, old viewer: no start
10 texts end equal, cleared text, own text cleared, composed/decomposed: no false note
11 note twice (guard and save), note lost with the refresh after the save, field gone / other word open / view hides it
12 a meaning or example deleted while somebody wrote in it
13 page closed or connection lost before the answer
14 an endless loop of refusals
15 wrapper drops the condition (normalising, validating, notifying, recording)
16 part of speech and other choices: no text, no note
## What became of each
1 test: a mocked project refuses twice, the third save names the newest text; both backends refuse a seen text that changed again (UpdateEntryTestsBase). In a CRDT project comparing and saving is one transaction with #356.
2 test: two saves sent without waiting, the second names nothing. Saves of a project run in the order sent (ProjectSaveQueue).
3 tests: the shared cases of same-text.fixture.json now also run against replaced-texts.ts, plus writing systems, custom fields, translations, reference; formatted text in Playwright and in the real app.
4 deleted: the save is refused as before (test). Restore and "Undo merge" save through the same function; no test: a deleted word can't be edited, so only a change that came right before the deletion could be met.
5 test: moved sense is saved in CRDT; a FieldWorks project refuses the whole edit, as it always did for moved parts, and theirs stays.
6 the comparison is with the stored state, whoever changed it. A sync that comes after the own save: later one wins, as before. No run with a real sync.
7 the text typed back to the start isn't an edit. Formatting taken back: fixture case.
8 both backends in the conformance tests, two windows in the real app in both.
9 updateEntry without a start is unchanged: plugins, local web API.
10 fixture cases, Playwright, real app. Cleared text: the note for cleared texts.
11 found by the real app: with a fast answer the note was shown in the word that was being left. Now: fields of a word being left don't count, and a note gone within 5 seconds becomes a message.
12 the deletion wins as before, and a message has the texts that went with it (test).
13 closed page: the own text is stored (8 of 8 closings in the real app); nobody can be told. Lost answer: saved, not named; theirs is in the history of a CRDT project, nowhere in a FieldWorks project. OPEN.
14 gives up after 20 refusals, with the message that it wasn't saved (test).
15 the parameter is required, so a wrapper that drops it doesn't compile; normalising tested.
16 no text, so nothing is said, as with the note while typing. A replaced recording is named as "Recording".
## Traps
- Reading a FieldWorks project over the HTTP API while a window saves breaks it (known, #408 to #410). two.mjs reads through a third window there.
- Closing a page behind Playwright's WebSocket proxy can lose its last message: once in two.mjs; without the proxy 16 of 16 were stored, new and old code.
- The demo's updateEntryOverNewer has to go through its updateEntry with the same arguments: nine tests hook that.
## State 07:55 UTC
Pushed: #399 32082d1a9, #167 77e279c0a (merge only), #185 87a27faa6, claude/lab-open-word-31 d8caf3615 (on 901072ea1). CI unread. Not merged up: #373, #390 and the others above #399 (`onlyIfUnchanged` became `onlyIfStill: Entry?`, so their own calls and mocks need the new argument).
Ran on the lab branch: .NET SaveIfUnchanged 3, LcmCrdt 16, FwData 13, MiniLcm 168, SavesAfterMerges 8; vitest 423; svelte-check, eslint without errors; Playwright changed-elsewhere (20, one test selector corrected since and rerun on #185), and 315 related tests of which 9 failed at first: 3 cold starts (pass when the server is warm), 5 by a first version of the demo (repaired, pass), 1 a reload that timed out (passes).
Robot: 42 histories clean: same 71000-71017 (first build), 71020-71031, fw 72020-72031. Control with the message taken out (plant silentReplace, not pushed to the robot's branch): found in 71020, 71022, 71024 and 72028, not in 72021, 72022, 72026, 72031.
