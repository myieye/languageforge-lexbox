**Added in the thirty-second batch** (restoring a deleted meaning or example, one edit at a time in FieldWorks projects, and saves that say what they replaced). **Read this first:** whoever saves still wins, but the text of the other person is now shown to copy, also when only the save found it. In a FieldWorks project the comparison and the save are one step, so nobody can change the word in between. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and #408 | **Met here for the first time:** comparing and saving happen in one edit of a FieldWorks project. A refusal ends that edit, so the second save can't wait for the first. New test: four windows save over each other's text 100 times, and each text is either the last one or named to whoever replaced it |
| #399 and #185 | What only the save finds in the open word is shown below its field, and as a message when the field is gone or another word is open. The condition of a save is an entry now, not yes or no: the state that may be replaced |
| #399 and #406 | Who deletes a meaning in which somebody else wrote a moment before gets both messages: their text to copy, and **Restore**. New test at 1280 and 390 pixels |
| #408, #409 and #410 | Edits, saves and closing of a FieldWorks project wait for each other, and reading waits for the edit that is running. The local web API saves before it answers |
| #410 and #228 | An edit through the local web API whose word is deleted while it waits is answered with "not found" |
| #296 and #408 | An id is checked in the edit that creates the object, so only one of two at the same moment gets it |
| #406 and #143 | The search for restored words covers restored meanings, follows merges and knows a meaning as an end of its link. **A test didn't compile after the merge without a conflict:** it used the old name of that search. New test: a restored meaning gets back a late link from a word that was merged, before or after |
| #406 and #298, #273 | One message at a time offers to take back a deletion, a merge or an added meaning. It goes after half a minute if the same can be done elsewhere |
| #308 and #370 | When FieldWorks changed the tree of meanings, the sync only compares meanings with the same parent. So a new parent doesn't undo a move in FW Lite |
| #309 and the pictures | An own picture, and text typed while it is saved, isn't taken for somebody else's change |
| #413 and #302, #380 | Activity and the history name things in the project's first writing system |
| #414 | A recording or picture that its device hasn't sent yet says so instead of "File not found" |
| Both sides on one word | **Two rules met here.** The order of meanings is judged among those with the same parent, as FieldWorks keeps it. Where neither side saw the other's move, both moves have to be there. A subsense that isn't behind its parent is still judged by the whole list |

**Known limits:** When the page closes or the connection breaks before the answer, the own text is saved, but nobody is told what it replaced. In a CRDT project that text is in the history, in a FieldWorks project nowhere. A change that arrives with a later sync isn't compared. Single items of a FieldWorks project, such as one picture, are still read without waiting for an edit. A meaning deleted in a FieldWorks project can't be restored here. Those of batch thirty-one still hold.
