**Added in the thirty-first batch** (what happens when two people change the same text, unsaved work kept apart by user, the order of words that look the same, and FieldWorks merges as FwHeadless ships them). **Read this first:** the sync doesn't repeat merges made in FieldWorks unless a setting says so, and the sync checks now run that way too. In a picture's caption the text of the other person now stays, where the own one replaced it before without a word. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and all wrappers | A save has to say whether it may replace a newer text. A wrapper that forgets it doesn't compile. The backend and the viewer compare by the same 56 cases |
| #167, #251 and #374 | Text, words and recordings that aren't saved yet stay with the user who made them. Before a project is deleted from the device, the question says when some are left, and they go with it |
| #167 and #225 | **Fault found here:** when only the rest of a project's files couldn't be deleted, its unsaved texts stayed and turned up in the next copy. What another open window keeps goes too |
| #303 and #185 | **Fault:** a text that somebody else changed in the custom field being typed in was replaced without a word. The note with that text now shows there too |
| #167 | **Fault:** the same for a picture's caption while its dialog is open. Their caption stays, and the own one is shown to copy |
| #157 | **Fault:** the same for the new name of a part of speech. Their name stays, and the own one is shown to copy |
| #336 | **Fault:** a plugin's change replaced what somebody else had written while the user was asked. It is refused now |
| #298 and #399 | Text typed in a word that was merged away is shown to copy when the word is left, instead of being called deleted or dropped. From the reader of batch thirty |
| #125, #397 and #398 | Words that look the same and match by a gloss come in the order of their morph types, as in FieldWorks projects. The filter "Equals" finds an example by each of its translations |
| #396 and #354 | On a low screen the drafts and conversations stay reachable below a new comment |
| #143 and the merge setting | The sync brings back what was moved into a restored word, instead of deleting it in FieldWorks. A link that went with an earlier delete is found, and what can't come back isn't looked for again in every sync |
| Random merges | One test keeps both options: merges not repeated, and parts that FW Lite moves |

**Known limits:** The code of a plugin and a custom view are still replaced by the later save, and nothing is said. Who signs in as somebody else inside an open project counts as the user before until it is opened again. An edit that waits for a lost connection isn't kept apart by user. Undoing a merge on a device that doesn't have FieldWorks' newer text yet replaces that text. Those of batch thirty still hold.
