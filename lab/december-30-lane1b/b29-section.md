**Added in the twenty-ninth batch** (a save that is refused when somebody else changed the same text, what was typed in a word that FieldWorks merges away, meanings that a phone moved into a deleted word, typing on while a dialog closes, a user guide link, semantic domains in the preview, and larger system text). **Read this first:** #399 closes the gap between the last look and the save in tasks, on the page for adding words and in the dialogs. The open word in Browse still keeps the own text (#277), and #185 says so. **#391 changes what the sync writes when somebody merged words in FieldWorks** while the setting for merges is off, which is the default: what was typed in the merged word goes along. **Model versions, change types and migrations:** none, in FW Lite and on the server, so the next batch still takes model version 11, and projects of the last batch open as they are. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and #391 | A task is open while the sync brings what others typed in the merged word. The save in the word that stays is refused and both texts stay, a text that starts from the joined one is saved, a removed word stays when it got more, and nothing brings the merged word back. New tests, with the setting on and off |
| #399 and moved meanings (#143, #385) | **Fault found here:** a save that must not replace anything did replace a newer text when the meaning was in another word by now. Fixed here and on #399 (0183588aa), with a test for both kinds of project. FieldWorks projects refused it already |
| #385 and #391 | They change the same step of the sync. #391 now starts from what #385 leaves. New test: a late move into a deleted word, whose old word FieldWorks merges at the same time |
| #399 and #251 | A recording that is taken up again keeps its id, so a full device doesn't lose it. The test of that is here now |
| #390, #392 and "Add and start another" | The last word opens with the focus on the word as a whole, so letters typed on don't change it. A meaning that was added gets it on the row of its gloss |
| #390 and Browse | The last word is still open when Browse is opened again, so a test of #390 takes one step less here |
| #400 and #392 | The dialog for a new meaning or example keeps what was typed when the word leaves the screen, e.g. when a tablet is turned |
| #393 and the menus of words and projects | Holding opens only the menu, also in the list with photos and sounds |
| #394 and #310, #316, #298 | The link opens the page about the meaning index, adding words, merging and activity too |
| #395 and #298 | The preview of a merge shows semantic domains too |
| #396 and #316, #298 | The test with the largest text also covers adding words, possible duplicates and the merge screens |
| #293 | A word without a headword doesn't get its old homograph number back in FieldWorks. A merge of its own (2765df506), so it can be taken out alone |
| CI | A job of its own for the LcmCrdt tests, eight parts for WebKit, and the times of the .NET tests are kept |

**Known limits:** what a phone that was offline sends for a word after its merge has arrived is lost, and so are comments on a merged word and new links to it (#391, setting off). A save that arrives by sync after the own one still wins by its time. An example that was moved alone into another word isn't compared by #399; found by reading, not tried. Those of batch twenty-eight still hold.
