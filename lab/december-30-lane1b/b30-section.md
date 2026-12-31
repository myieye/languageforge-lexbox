**Added in the thirtieth batch** (search and filters by more fields, a new order of the results, the list by gloss with notes, text typed in a word that somebody else deleted, and 120 more replays of FieldWorks history). **Read this first:** #398 searches the notes of words, so the search table gets one more column. **One new migration**, `20261230212754_AddNotesToEntrySearchTable`, the last one: opening a project the first time empties and refills the search table. With the 1,462 words of sena-3 that took 7 seconds from the last batch and 19 from `develop`, on a busy machine. **#125 changes the order of "Best match"** for everybody: after the matches in the word come its other forms, then glosses, with an exact gloss first, then definitions, then the rest. **Model versions and change types:** none new, so the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #398 and #298 | After a merge a search in notes finds the word that stays, and after an undo the two words as before. New test, which also asks the filter by note (#397) and the list by gloss, and compares with a rebuilt index |
| #398 and #143 | The note of a deleted word isn't found, and is found again once the word is restored. New test |
| #397, #398 and #399 | A note that was refused because somebody else changed it isn't found, the other one is. New test |
| #398 and the list by gloss | That list has a search of its own, which now looks in notes too: every meaning of the word is listed. Test for both kinds of project, and for the filter by one field |
| #398, #321 and #192 | **Gap found here:** the check that the index is current after random edits compared neither notes nor custom fields, so it passed with a planted mistake that skips changes of a note. It compares both now and fails with that mistake. The index itself was right. Not on the branches of #192, #321 and #398 yet. An app from before this batch leaves the new column empty, and the next opening here fills the table again |
| #397 and #162, #321 | The new fields stand in the same filter as "Is empty" and the custom fields, also with the largest text and on a phone |
| #125 and #386 | The demo project sorts results like the backend |
| #396 and #162 | The title of an open word stays readable with large text beside the buttons for the next and previous word |
| #298 and #277 | What was typed in a word that somebody else deleted is no longer dropped without a word when the page closes: the app says that it isn't saved. Whether a missing word was merged is asked again after a lost connection |
| #298 and reversal entries | Beside "Undo merge" the app says that reversal entries keep the other meaning when two meanings were joined. The guide here leaves out "Undo merge", so it doesn't say it; the guide on #298 does |
| #395 and #156 | The preview shows semantic domains under their new name |
| #399 and #391 | Examples that moved into another word are compared too, and nothing is saved in a word that was deleted. From the second reader of batch twenty-nine |
| #401 and #162 | No error message when a list is left while it scrolls. The test of a slow step to the next word picks its row by name now, because the list may scroll by itself just before the click |
| #132 and the replays | One list of known failures with the entries of both, for 91 commits. A second Claude judged the new ones; no person did |

**Known limits:** "Is empty in an example" doesn't list words without examples. The note about reversal entries only shows when merges are switched on. Those of batch twenty-nine still hold, apart from the example that was moved alone.
