# User docs on batch 33: what changed, and where each passage belongs

Branch `claude/lab-docs-on-batch33`, cut from `claude/lab-batch33-lane2` at 8966b5c2e. Checked on December 31, 2026 in the running
app (FwLiteWeb, with merging in Harmony projects off, as it ships) with the example project, and sena-3 as a Harmony project and as a FieldWorks
project, at 1280 × 800 and 390 × 800, and in the demo project. Not checked: a project on Lexbox (login, sync, roles), a real phone, a real
screen reader, the texts for a file that hasn't arrived (read in the code).

## Changed on batch 33, by pull request

| Page | Change | Belongs to |
| --- | --- | --- |
| comments.md | The button that sends a comment | #186, there |
| record-audio.md | Listen, then **Save audio** or **Discard** | #197, there |
| record-audio.md | **This file hasn't arrived yet** | #414, but the page only exists from #197 on |
| getting-started.md | The order of the results | #127 (its rule is in #125), there |
| merge-words.md, "Someone else merged the word I was working on" | A merge made in FieldWorks comes as moves and a delete, so FieldWorks Lite says **This word was deleted**. The page claimed more | here only; on #389 once its switch is decided |
| activity.md | Restoring from there | #406 or #144, but the page only exists on #198 |
| keyboard.md | Arrow keys in every list, screen readers | #412, but the page only exists on #351 |
| merge-words.md | What happens to a text written in a merged word, and **Text kept automatically after merging “...”** | #407, there (157954360) and **not here**: it can only be seen with merging switched on |
| technical/sync/harmony.md | The same, technically | #407, and here with a sentence that released apps don't offer merging in Lexbox projects |

#407 is in this branch (picked, so its commit ids don't show). While merging is off, keep the last section of merge-words.md from here; when it goes on, add the passage of 157954360.

## Changed on batch 26, by pull request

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
| `OfferMergingInCrdtProjects` | merge-words.md, "I merged two words by mistake" with **Undo merge**, and "I merged two words, and now both are there again"; review-words.md, the bullet about merging; what #407 says in merge-words.md about texts written in a merged word |
| `plugins` | add-words.md, the two Swadesh lists |

## What a user sees, and its page

| Feature | Page |
| --- | --- |
| Add words, word list, topics | add-words.md |
| Special letters | special-letters.md |
| Mark reviewed, "to review" | review-words.md |
| Meaning index | meaning-index.md |
| First view, default view, custom views, read-only fields, Display as | getting-started.md, views.md |
| Restore a word, a meaning or an example, undo a change, older version | faq.md |
| Tasks, filters | tasks.md, filter-words.mdx |
| Larger text, screen readers | faq.md, keyboard.md |
| A file that hasn't arrived | record-audio.md |
| Turn on audio, recordings in the field | record-audio.md, getting-started.md |
| Search in definitions, notes and custom fields, the order of the results, a filter by one field, filters that hide words, letters, gloss sort, next word, "13 of 56" | getting-started.md |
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

The screenshots were taken again with `task docs:screenshots`: they show the same as before, only the font is drawn differently on this
machine, so the old files stay.

## Seen on batch 33

Fixed, each with a test, on its pull request and here:

1. **"Local only", "Only on this device" and "Audio saved locally"** for the same thing. Now "on this device" everywhere (#332).
2. **The example project called its languages "en" and "de"** where the name is shown: Tasks said "en Eng" beside "French fr", Add words "Word de" (#384).
3. **Dashboard:** two cards beside each other counted different words, 4 / 9 for examples and 6 / 8 for parts of speech. A word without a meaning only counts in the card for meanings now (#384).
4. **Activity called a recorded word "(no headword)"** in the FieldWorks Lite view. Now "(no text)" (#198).
5. **After restoring a meaning or example** nothing said that it worked, but it does for a word (#406).
6. **The filters said "after the words"** in the FieldWorks Classic view (#398).
7. **What's new:** the line about comments had no **Read more**, though there is a page (here only: #327 doesn't have the page).

Fixed after that, on claude/lab-batch33b-lane2, each with a test on its pull request:

1. **One box, two words:** the box above the words says "Search 1,462 words", as the shortcuts and the guide (#332).
2. **A deleted meaning or example** also says that it can be restored later in Activity (#406).
3. **A meaning without a text** is "No gloss" in Activity too (#198). The list of histories of a word still says "Untitled".
4. **Activity in a project that is on no server** has no crossed-out cloud and no "Not synced" (#198).
5. **After a recording:** "Record again" (or "Select another file") instead of "Discard" beside "Cancel", and "1.9 sec" instead of "01.92" (#240). record-audio.md quotes it here only: #197 doesn't have #240.
6. **Empty examples don't count as examples** in filters, on the dashboard, in tasks, for plugins and in the demo project: an example counts with a sentence that isn't blank, in any writing system, so a recording counts too. "Missing: Example translations" looks only at examples with a sentence, and needs a translation with a text (#190).
7. **"Headword A-Z"** is "Word A-Z" (#162), and the dashboard says "Languages of the words" and "Languages of the meanings" (#381), in the FieldWorks Lite view.
8. **In a task, the edge around the last field** was cut off above the buttons (#190).

Left on purpose:

1. **"Reset" in the filters and "Clear filters" above the list** aren't the same: Reset also clears the search and goes back to the view's own choice of morph types, Clear filters keeps the search and shows all morph types. One name for both would hide that.
2. **"Match diacritics exactly" is a switch and "Also search definitions..." a checkbox:** the checkbox has a third state, on for this search only, which a switch can't show.
3. **In the merge screens, "2 examples" counts empty ones too:** they move with the word.

Empty strings and spaces elsewhere: a gloss, definition, sentence or translation that is an empty string counts as missing everywhere. One of
only spaces counts as filled in for glosses, definitions and the filter by one field. A meaning always counts as a meaning, also without a
gloss and definition: the tasks **Gloss** and **Definition** find those. sena-3 has neither spaces nor such meanings.

## Seen on batch 26, all fixed since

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
