# Screen reader audit of the viewer, December 31, 2026

PR **#412** `claude/screen-reader-names` @ 5c503678e, draft, from develop. Lab `claude/lab-accessibility` (on 7b65b6184), #412 merged plus fixes for newer screens. No CI on the lab.
Method: axe-core 4.14.1 (temporary install) on 10 views, 15 word/dialog scenes, 7 sidebar dialogs x phone/desktop x light/dark; Chromium's own accessibility tree over CDP (NOT Playwright's names: they trim spaces and hid the two worst faults); keyboard-only flows; a recorder on every live region. Scripts: /tmp/run/a11y (sweep.mjs, flows*.mjs, check.mjs), snapshots in snap/.

## Can someone who can't see the screen ...? (lab, after the fixes)

| Task                                                                                                                                                                                                                                                                                                                | Result                                                                                        |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------- |
| Add a word                                                                                                                                                                                                                                                                                                          | Yes. "No similar words found" and errors are said; the focus lands on the new word            |
| Find a word                                                                                                                                                                                                                                                                                                         | Yes now. Rows were silent before; the number of results is said                               |
| Edit a gloss, know field and language                                                                                                                                                                                                                                                                               | Yes: "Gloss Eng, English (en)", in group "Meaning 1"                                          |
| Delete, restore                                                                                                                                                                                                                                                                                                     | Yes. "This word was deleted" is said; Restore now puts the focus on the word                  |
| Record                                                                                                                                                                                                                                                                                                              | Yes. The focus now goes to play after stopping; "Audio saved locally" is said                 |
| Comments                                                                                                                                                                                                                                                                                                            | Yes. Focus was lost after a reply, fixed. Sent/arrived comments are not said                  |
| Task                                                                                                                                                                                                                                                                                                                | Can open one and reach its words (focus fixed). Not walked to the end by keyboard             |
| Merge                                                                                                                                                                                                                                                                                                               | Yes. Results silent before; number now said; merge screen well labelled; result and Undo said |
| Said without focus: saved (nothing, on purpose: autosave), save failed (toast), others changed the field being typed in (status), sync stops (new, once). Not said: other people's changes to other fields, a finished sync outside its dialog, chosen semantic domain/part of speech beyond the field's new value. |

## Faults by whom they stop

Fixed in #412 (on develop): silent rows; blank icon-button names (hides #183's names too); unnamed filter pickers; no meaning/language on fields; focus lost after sidebar view, opening a task, refused new word/meaning/example, stopping a recording; unnamed phone drawers and progress bar.
Fixed in the lab only, belongs on:

- comments reply focus (`CommentReplyInput.svelte`): code is on develop, but its demo has no comments to test with
- focus after Restore / undo merge (`EntryView.svelte`): the branch with `focus-area.ts` + restore
- closing a word on a phone focuses its row (`BrowseView.svelte`): the branch with `focus-when-loaded.ts` (letter finder)
- merge picker: grid + number of results (`MergePicker.svelte`): the merge branch (#268 stack). Link picker number of results: develop's `EntryOrSensePicker.svelte`
- open word is heading level 1, so it is found among the list's headings (`EntryView.svelte`)
- sync that stops is said once (`ProjectSidebar.svelte`): #156
- "Copy" name in error toasts (`notifications.ts`); histories of parts as plain buttons (`PartHistories.svelte`)
  Open, not fixed:

1. "Resolve" is a button inside the button of a comment thread: many screen readers can't reach it. Needs a small layout change.
2. Texts in the dictionary preview run together ("nzakaziNounEng slavePor"): add spaces between the parts.
3. Page title is always "FieldWorks Lite"; no heading 1 on activity and browse without a word.
4. Every word in the list is a heading of level 2 (tests of many branches look for it).
5. On a phone, opening a view from the sidebar leaves the focus on the page.
6. Home on develop: silent rows inside links; gone in the new home screen. Home on the lab not audited by hand.
7. Next/previous word says only the place ("4 of 1,387"), not the word.
   Contrast (not changed): link buttons in What's new, dark blue theme: 3.79 (needs 4.5); code in the highlighted semantic domain, light: 4.44. No existing token fits without changing other places. Develop's pale grey: #184.

## Merge notes

- `[role="table"]` in tests becomes `[role="grid"]` (lab: 7 files). ListItem needs a role="grid" parent or role={undefined}.
- Conflicts in the lab: 12 source files + catalogs; took the lab side and applied the edits again. Drop the button-name and link-name exceptions in screen-reader.test.ts once #183 is in (done in the lab).
- Vite served an old file once after many edits: a "failing" name was stale. Touch the file or restart.

## State at the end

- Lab head 51ae1b62c. 786 Chromium UI tests of the lab, machine under heavy load, files changed under the running server: 777 passed, 9 failed. Five were caused by this work and are fixed and rerun: a test that expected one image in a card (labelled icons are images now), and four that look for rows in the histories of meanings (a plain button there was the wrong choice). The other four passed when rerun: `subsenses.test.ts:57` (page didn't load), `word-list.test.ts:173, 191, 212` (two of them timeouts; all three then 5 times each, see below).
- #412: CI green at 5c503678e (Fork FwLite 52919755897, Fork UI 52919755954).
- Not run: WebKit on the lab, test files whose names didn't match my list (plugins, home, rich text, sharing and others), a whole run on the final lab head, home by hand.
