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
