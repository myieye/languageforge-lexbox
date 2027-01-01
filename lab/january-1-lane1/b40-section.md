**Added in the fortieth batch** (undoing one of several merges, pictures and comments in merged meanings, what Activity says about links and moves, and faults that a user of the whole app found). **No migration, no model version, no change type.** One rule inside model version 4 changed (pictures in merged meanings), which no release has yet: a test project in which meanings were merged needs its snapshots rebuilt, so make a new one. The next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #288, undoing one of two merges | **Cured:** when two words were merged into a third and the first merge was undone, the third one lost texts and the part of speech that the second one had too, also in custom fields |
| #288 and what FieldWorks adds | A meaning or example that FieldWorks added to a word while FW Lite merged it goes back with that word when the merge is undone |
| #288 and pictures | A late edit of a caption in a merged meaning no longer takes back a newer picture, nor the other way round |
| #385 and #288 | **Cured:** what came into a word through a merge in FW Lite was lost when FieldWorks had deleted the word it was moved into, or had taken it out of a word that FW Lite deletes. It is kept in both now |
| #391 and pictures | A picture that is in two meanings no longer stops the sync when FieldWorks merges their words |
| #302 and pictures | **Cured:** restoring an older version of a meaning could bring back a picture that is somewhere else already, and then the sync stopped at every try. It comes back under a new id, and in its old place in the order |
| #233 and #288 | The reversal index no longer shows the link of a merged meaning that FieldWorks removed |
| #354 and #288 | Comments on a deleted meaning or example go along when its word or meaning is merged |
| #302 and #293 | Restoring a word's older name updates the numbers of the other words with that name |
| #298 and #308 | The merge page shows a subsense below the meaning that it goes to. In a FieldWorks project it says that joined meanings keep only one status, sense type and inflection class |
| #298 and Activity | Activity says when a link was not made because somebody else's closed a circle, and which word a moved meaning came from. The history of a meaning has the merge that joined another one to it |
| #272 and #288 | A word keeps its former lexeme form when a device that doesn't know the swap merges another word into it |
| The page for adding words | The chosen topic is still there after the app was closed or killed, for 12 hours |
| Smaller ones | A custom text typed after a failed try goes along when a meaning is added to an existing word. Deleting a meaning, example or picture in a FieldWorks project says that it can't be undone. On a phone, what "Help & more" opens scrolls into view. A word that was deleted and restored before a sync stays open |

**Known limits:** When two people merge the same three words differently before either hears of the other, and one of them merges all three, the remaining word can lack texts and the part of speech of the others; undoing the merges brings those back. An undo can leave a text that nothing in the word has any more. Undoing a merge replaces a text that FieldWorks wrote since, if that hadn't arrived; the history has it. An older version of a meaning doesn't say that its picture is in another meaning by now. Those of batch thirty-nine still hold.
