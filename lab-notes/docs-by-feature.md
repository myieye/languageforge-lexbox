# User docs on batch 26: what changed, and where each passage belongs

Branch `claude/lab-docs-on-batch26`, cut from `claude/lab-batch26-lane2` at b61387e11. Checked on December 30, 2026 in the demo
project and in FwLiteWeb with the example project and a sena-3 FieldWorks project, at 1280 × 800 and at 390 × 800.
The backend was the build of batch 26 at a21553e76. Not checked: a project on Lexbox (login, sync, roles), a real phone, recording.

## Changed here, by pull request

| Page | Change | Belongs to |
| --- | --- | --- |
| add-words.md | The real name of the start button, no Plugins (beta), gloss sort instead of Possible duplicates (not in Lexbox projects), screenshot `add-words` | #349 (list), #316 / #365 (page and screenshot) |
| allomorphs.md | "Classic FieldWorks projects" | #328, or #332 which renamed it |
| comments.md | No section about comments on a meaning (beta); what the button looks like; comments of a deleted word | #354 for the section, the rest #186 |
| faq.md | No "start a new dictionary" (beta); **Restore** above a word that is still open; a project that isn't on Lexbox isn't backed up | #331, #144 for Restore |
| getting-started.md, index.md | No link to "Start a new dictionary"; "Add many words" was missing in the guide's list | #331, #316 / #365 |
| keyboard.md | "Help & more" | #351, or #332 |
| merge-words.md | Only what a FieldWorks project on the computer can do. No undo, no merging by teammates in FW Lite | #298, #280 |
| review-words.md | No bullet about merging and undoing it; the text that the app really shows | #309 |
| start-a-dictionary.md | Removed, the feature is in beta | #331 |
| views.md | "New custom view", "Create view", "Save view" | #334, or #332 |
| `project-word-open`, `sync-*`, `view-options`, `home-*`, `word-changed-since` | Retaken | #332 changed most labels in them; retake once at the end |
| `tests/docs-screenshots/*.ts` | `word-changed-since` had stopped working (the demo needs a history now), `sync-lexbox-tab` could be taken while loading, `project-word-open` shows a project as on Lexbox | #309, #7, #298 |
| `src/lib/i18n/docs-labels.test.ts` | New: a label that `fw-lite/` quotes after "choose", "press", "under" and so on has to be in the app | #332 |

`docs-labels.test.ts` runs with the viewer's unit tests. It doesn't run in CI for a change to `docs/site` alone, and it doesn't see labels
that stand after other words.

## To bring back when a switch goes

The removed texts are in git: `git show b61387e11:docs/site/fw-lite/<page>`.

| Switch | Text |
| --- | --- |
| `new-dictionary` | start-a-dictionary.md, and its links in index.md, getting-started.md and faq.md |
| `comment-on-meaning` | comments.md, "Comments on one meaning or example" |
| `OfferMergingInCrdtProjects` | merge-words.md, "I merged two words by mistake" with **Undo merge**, and "I merged two words, and now both are there again"; review-words.md, the bullet about merging |
| `plugins` | add-words.md, the two Swadesh lists |

## What a user sees, and its page

| Feature | Page |
| --- | --- |
| Add words, word list, topics | add-words.md |
| Special letters | special-letters.md |
| Mark reviewed, "to review" | review-words.md |
| Meaning index | meaning-index.md |
| First view, default view, custom views, read-only fields, Display as | getting-started.md, views.md |
| Restore, undo a change, older version | faq.md |
| Turn on audio, recordings in the field | record-audio.md, getting-started.md |
| Search in definitions and custom fields, filters that hide words, letters, gloss sort, next word, "13 of 56" | getting-started.md |
| Add as new meaning, morph type, subsenses, unsaved text, changed by others | getting-started.md |
| Sync status, no access, not on Lexbox | how-sync-works.mdx |
| Custom fields | custom-fields.md |
| Parts of speech, semantic domains, variants | their own pages |
| Unread comments, commenting without an account | comments.md |
| Activity types, history | activity.md |
| Merging, possible duplicates, allomorphs (FieldWorks projects on the computer) | merge-words.md, allomorphs.md |
| Shortcuts, fonts, right-to-left, app language, What's new | keyboard.md, faq.md |

Without a page, as on develop: Dashboard, Media manager and pictures.

tasks.md and filter-words.mdx are in #394 as they fit `develop`. The rest came with: #167 (closing a task saves, skipped text is kept),
#334 (read-only fields have no task), #162 (**Clear filters**, a button for each filter, **Show all**), #309 (**To review**), #376 (**Incomplete words**).

## Seen in the app, not fixed

**December 30, on claude/lab-small-faults-3: all twelve are fixed there.** 1, 2, 3 (filters), 4 and 9 are #384; 12 is #386; 7 is on #298, 8 on #309, 6 on #198, 11 on #349 and #375. 3 (dashboard) is claude/lite-words-on-dashboard and 10 is claude/add-meaning-in-page. 5 exists only where #332 or #376 meets #351: whoever merges them changes "New Word" in `KeyboardShortcutsDialog.svelte`. In 6, only the history says what was written then; the activity goes on using today's names on purpose.

1. **The example project sorts B before A.** Home, Create example project, open it: Banane, Beere, Apfel. `ExampleProjectData` has that rule on purpose, but it is the first thing a new user sees and looks like a fault.
2. **Phone, filters:** scroll down in the filters. The text goes through behind **Reset** and can't be read there.
3. **The FieldWorks Lite view says "entries" and "senses":** Dashboard ("Total entries", "Entries with senses", "Lexeme form", "Vernacular writing systems") and filters ("Incomplete entries", "Entries missing...", "Any Ws"). Everywhere else it is words and meanings.
4. **Two writing systems with the same name:** on the dashboard of the example project both cards are called "Deu" (the editor says "Deu" and "de IPA"). In sena-3 the editor has two rows called "Sen".
5. **"New Word"** in Keyboard shortcuts, "New word" on the button.
6. **History shows the present text for the first entry:** change a gloss, open the history of the meaning. "Added meaning" already names the new gloss.
7. **Merge with another word:** for "a" the whole first screen is affixes that can't be merged. Words that can be merged would be better first.
8. **Desktop, once a word is marked as reviewed:** the button "to review" pushes the view options into a row of their own.
9. **Phone, comments:** the handle for the height lies partly under **Start a conversation**, which is there twice while there are no comments.
10. **Phone, open word:** **Add meaning** covers fields, and with the special letters there is little room left.
11. **A pasted list with semicolons** isn't split into columns, only a CSV file is. The whole line ("water;1") becomes the meaning, and nothing says so.
12. **Only in the demo project:** the FieldWorks Lite view lists prefixes and suffixes although its filter says "Words and phrases", so `project-word-open` shows them too; and Best match puts an exact match last. With sena-3 the exact match is first.

## User guide link, topics in the preview, larger text

- #394 (User guide link, Tasks and Filter pages): with #310, #316, #298 and the activity page, add their views to `guide-pages.ts`, as here. What's new gets the Tasks page.
- #395 (semantic domains in the preview, on #135): the preview of a merge (#298) shows them too.
- #396 (larger text): `HomeSectionHeading` wraps here instead of the heading in `Server.svelte`. The test has three more screens.
- Not solved: under "Specific field" in the filters, the field select gets very narrow at 200%, 360 pixels wide (`SearchFilter.svelte`, changed by claude/lab-field-filter).
- Second reading (claude/lab-readsteps): #396 now also wraps long semantic domains, keeps dialogs as wide as the screen, and lets a new comment scroll. Only here: **Join with another meaning** wraps; tests for the merge screens, a new comment, **User guide** and holding a project on the home screen, which need this branch.
- Seen there, not fixed: on a phone, close a task and go to **Browse** right away: two error messages. `getScrollOffset` is in `selected-entry-follower.svelte.ts` on `develop` too (its timer runs after the list is gone); `reading 'id'` is `taskId` in `SubjectPopup.svelte`, from claude/clearer-tasks. **Show selected** loses its left edge in a narrow list at 200%.
