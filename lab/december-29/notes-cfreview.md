# Review of #303 (started 13:03 UTC, worktree cfreview on local branch cfreview-local -> pushes to claude/custom-fields-4-screens)
## My own list, before reading tests/notes
1. Typing in ws A, sync brings ws B of same multi field: B must survive (withText uses live texts). Needs deep-reactive entry.
2. Typing in A, commit, then type in B before the save returns: A must stay.
3. Same ws changed by sync while typing: typed wins, other in history.
4. Single text: typing en, fr arrives -> stays on en; replaces fr; combined branch may refuse.
5. Field deleted while typing / after commit before event / renamed / turned unsynced.
6. Close word, switch word, switch view, leave project, close app while typing.
7. Texts of a deleted field left in the shown word must not block other saves.
8. Older backend / unknown customFields null: not shown, never cleared.
9. View storage: id prefix, unknown ids kept on edit, order, definitions not loaded when form opens, base switch.
10. Readonly role; deleted word; restore keeps custom texts.
11. Lite only-with-text: how to add the first text? cleared text disappears after reopening.
12. Existing custom views: fields invisible, no hint.
13. Same label twice: indistinguishable in the editor. 14. RTL label/text. 15. formatted spans kept. 16. New word dialog with custom fields only. 17. History/diff of deleted field. 18. project with none: no empty heading.
## Progress
- 6+ planted bugs: caught: stale texts, id format, language of a cleared single text. Not noticed: finished edits kept (a later sync change stays hidden), base switch in the view form drops custom fields, unfinished-typing loop in onDestroy (dead code, removed), object-id guard and hadText reset (not reachable today). Tests added for the first two.
- "More fields" menu in Lite + a note under the view list for custom views without custom fields (ux-expert). Pushed 8619f6375, and a test fix that explains the WebKit failure in runs 52524946421/52524949565 (fill() appended at phone width).
- Real app: phone + desktop, More fields, one sync round with a liblcm project, rename, two devices through a folder: all texts converge.
- Offline single text on the combined branch: see below.
- Offline single text (combined branch, real app): same language on both sides: the text is given back in a message, the rest is saved. If the offline edit also changed the text's language, the merged word had two texts and the backend refused all of it, other fields too (all given back in the message). Fixed in merge-edit.ts there, with a test.
- Left: a custom field that is empty before: offline text in one language and a text from elsewhere in another one count as a conflict, also where the field could hold both. The text is given back. Needs the definitions in merge-edit.
- Devin on dea3b3281: one severe finding, fixed (clearing vs a replacement in another language). CI started for both branches, not read.
- Worktree cfreview can go; my servers are stopped.
