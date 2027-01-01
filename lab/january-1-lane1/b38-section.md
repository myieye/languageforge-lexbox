**Added in the thirty-eighth batch** (what is kept of a word that FW Lite deletes while FieldWorks takes something out of it, and tests that notice new kinds of data nobody thought of). **No migration, no model version, no change type, and nothing that is stored changed:** the next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #385 and lane 2's rescue of meanings | FieldWorks moves a meaning or example out of a word, and FW Lite deletes that word. The meaning was kept before, but not what FW Lite had changed in it: texts, semantic domains, pictures with their captions, translations, examples and custom texts are kept now. Where both changed the same, FieldWorks wins |
| #385, second reading | **Faults found here:** an example that FW Lite had moved away was gone on both sides or had its old text, a picture that FieldWorks moved lost its caption, and the order of pictures and examples was lost. What FW Lite moved on after the delete is kept too |
| #257 and the sync | **Fault found here:** when a project couldn't be updated for a new version of the app, it synced all the same. A note typed in a word that had been merged meanwhile was then taken for sent, and hidden for good. Such a project doesn't sync, and the next start tries the update again |
| Every merge and new kinds of data | A test fails when somebody adds a text, a list or a kind of object that merging doesn't know |
| Restoring a part and the FAQ | The guide says where a restored meaning or example is when the place it was moved to is deleted too |
| #331 and every new project | The unfinished import is looked at after every step, not every 5 ms |
| The long tests and CI | Restores with a real older app, all pairs of edits, random merges and the large project run on request (`suite: long` of Fork FwLite) |
| Chorus and the sync checks | What Chorus loses between two FieldWorks users too is known by its exact text, and checked with two of them. So it isn't taken for a fault of the sync, and anything else still is |

**Known limits:** What FW Lite moves after it deleted the word stays where FieldWorks has it, nothing is lost. A picture that FieldWorks took out alone keeps its old caption. When both sides changed the order of pictures or examples, one of the two orders wins. Chorus can put a meaning into two words when one person moves it while another edits it. A citation form typed in a word that FW Lite merged meanwhile isn't taken along by the sync with FieldWorks (#288, its cure comes in the next batch). Those of batch thirty-seven still hold.
