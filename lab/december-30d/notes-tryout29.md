# Try-out 29: a FieldWorks project, its sync, and an update

Tested: claude/lab-tryout-29-lane3 (batch twenty-eight with the newest late-move fixes), own fault list first, then the screens, then the stored data.

## What people do that could go wrong (written before any test was read)

A project opened directly:
1. Edit one alternative of a text with bold, languages or a line break in it: the runs beside the edit change.
2. Change a word while FieldWorks parts that Lite doesn't show hang on it: pronunciation, etymology, lexical relations, reversal entries, text analyses, environments. Merge, delete, undo, move: what points at the word afterwards?
3. Correct the lexeme form of a word with allomorphs, a citation form, homographs: homograph numbers, the form in the other writing system.
4. Move a meaning with submeanings, examples and pictures up or down, or into another word, then undo.
5. Delete a meaning that a text, a variant or a complex form names; restore the word.
6. Merge two words, look, undo, and go on editing: ids, links, order, dates, pictures' files.
7. Allomorphs: change the type from stem to suffix (another class in FieldWorks), reorder, delete one a text uses.
8. Custom fields that Lite can't edit (date, list) are emptied when one beside them changes; clearing a text and typing again.
9. A picture or recording is added, replaced, removed: is the file there, is an unused one left alone, is the caption in every language kept?
10. The app is closed or killed straight after typing; the file is open in FieldWorks at the same time.
11. An editor and a manager see different things; a phone screen hides fields, and saving there drops them.
12. Right-to-left text: full stops at the end, direction marks, mixed scripts.

The same project synced:
13. A second sync isn't 0/0; a change goes back and forth.
14. Both sides change one word: order of meanings, moved in one and deleted in the other, merged in one and edited in the other.
15. A word merged or deleted on one device, edited offline on another.

An update:
16. The first start after an update is killed halfway; two windows open it; the disk is full.
17. Unsent edits, a half-typed word, chosen view, drafts of comments, unread marks: gone after the update.
18. The older app gets changes it doesn't know: does it stop, lose them, or send something back that undoes them?
19. The older app edits words that the new one merged, moved or gave submeanings.

## Log
- Part 1, FieldWorks project opened directly (30 words, 60 meanings, subsenses to level 3, 6 links, 12 allomorphs with environments, 9 custom fields, 8 pictures sharing a file, pronunciations, etymologies, relations, reversal entries, a text with analyses, sen/ar/audio): rich texts edited in the middle and at the end, Arabic, custom fields cleared and typed again, parts of speech, order, a meaning deleted that a text, a relation and a complex form use, allomorph added, morph types there and back, pictures added (Arabic file name, a name that exists), captioned, replaced, deleted, a recording, examples, a variant link, two merges (one with joined meanings, whose word is used in a text, a relation, two complex forms and a reversal entry), a homonym from the phone, server killed 150 ms after leaving a field. Raw .fwdata compared after every step: only the wanted objects changed, nothing dangling, every file there. FieldWorks can't open the file meanwhile. No finding.
- Annoying: the text fields in the recording dialog look editable but aren't.
- Part 2, round 1: a phone merges two words and moves meanings, an editor offline edits one of the merged words, links it as a variant, deletes a meaning, FieldWorks moves, nests, merges and renames the same words: 15/13, then 0/0, all four sides equal, replay equal. Known limit seen: texts typed offline in the merged-away word before the merge arrived are not shown until an undo.
- Round 2: the merge undone from the phone’s history after the sync, while the other side edits, moves and adds a picture and FieldWorks edits, nests, merges and deletes in the same words: 9/19, then 0/0, all equal; the texts typed offline are back in the word. (Known: parts only FieldWorks has, such as the pronunciation, stay with the word that remained.)
- Part 3: a team on develop’s app (view, chosen view and list mode, comments, words, picture, rich text edits, deletions, all unsent), one phone updated: everything kept, unsent edits went out, first sync of the new server 172/9 then 0/0, old and new device show the same. Killed at 100 to 3500 ms after the project was asked for, 17 times: the next start always ends in the same data as without a kill. (Develop keeps no drafts of comments, so none can be lost.)
- The old device beside the new one: merges, moves and nesting on the new device and in FieldWorks, edits of the same words on the old one: 6/7, then 0/0, texts land in the merged words; the old app shows both words until it is updated (known, #389). Then the old device updated with unsent edits in both merged-away words: all arrive (0/2, then 0/0), four sides and replay equal.
- Lists and settings changed in FieldWorks while two devices have unsent edits in them (custom field deleted, renamed, added, part of speech deleted and merged, domain and publication deleted, writing system added, hidden, moved to the front, allomorph deleted): 31/4, then 0/0, all equal; the person is told about the text in the deleted field. Finding, known (waits for the upstream change about hidden writing systems): the sync puts a writing system back that was hidden in FieldWorks. A word with everything deleted on one device, synced, restored on the other: equal to before on both sides, links and reversal entry included.
- Two windows at random (typing at the start, middle, end, over a selection and by paste; leaving by click, Tab, or straight to another word; examples, meanings, order, parts of speech, deletions, merges with undo, links): in the FieldWorks project, then in a synced one with the two devices exchanging every 1.5 s, and with FieldWorks edits and syncs running meanwhile: about 450 texts, none lost; every last sync 0/0, four sides and replay equal.
- The update of a project with 3,000 words, killed at ten moments between 2.5 and 12 s of its 10 s: always the same data as without a kill.
- One text of a random run was gone: typed in a translation while the other window deleted its example. Tried by hand: the first window is told, with the text that was typed.
- Hidden writing system, tried alone: hidden in FieldWorks, then a sync. Develop: every sync stops with "already exists". Combined: the sync works, but shows it in FieldWorks again (0/1). Known; it waits for the upstream change about hidden writing systems.

## Result

No new fault in the data, so nothing to fix. Findings:

| Finding | Real | On develop | Belongs to | How bad |
| --- | --- | --- | --- | --- |
| A writing system hidden in FieldWorks is shown there again by the next sync | yes, known | worse: no sync works any more | #200, waits for the upstream change | medium: annoying, nothing lost |
| The text fields in the recording dialog look editable but aren't | yes | not checked | none | small |

**Not tried:** FieldWorks itself, WebKit and Firefox, a real phone, the real Lexbox server and its roles beyond the editor role stored on a device, uploads of pictures and recordings (the stand-in has none), an update of a FieldWorks project's own settings, the first release's own branch (only the combined branch was killed halfway), a full disk, several projects at once. Pictures and recordings were changed in the FieldWorks project; in the synced one only pictures were added.

Scripts: `backend/FwLite/Tryout/scripts/t29` on claude/lab-tryout-29-lane3.
