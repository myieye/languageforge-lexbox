# notes-batch38 (January 1, from 09:09 UTC)
- #149: descriptions of batches 36 and 37 in, 241,239 bytes of 262,144. Old text: desc-old149.md. rows.py --write done at 192651811: 294 records changed, 0 failed.
- Branch claude/lab-batch38 = 192651811 + claude/lab-guards37 a49b01e95 + fixes of its reader. #385 at a24a64cb6 has the same without custom texts.
## Reader of 89b4fecc7
- EditsOfTakenOutPartsTests: every edit of FW Lite x every edit of FieldWorks of the same kind x what FieldWorks took out (meaning, example, both), each in a word that FW Lite deletes and one that it doesn't. Oracle: both must be the same.
- Faults: example moved away in FW Lite (gone on both sides, or old text, or back after a delete), picture moved by FieldWorks (caption), order of pictures and examples, single custom text when FieldWorks clears the other language.
- Left: moved in FW Lite after the delete: stays where FieldWorks has it, no loss. A picture that FieldWorks took out alone keeps its old caption. Both changed the order: one of the two.
- Seen on develop only: a meaning moved out of a word loses its examples when the word is deleted after that in one sync; FieldWorks' part of speech goes with the old word; FwData MoveExampleSentence doubles an example next to one that isn't there.
- Also found with the table run after a sync of the move: what FW Lite moved on after the delete was gone (MovedIntoDeleted). Both orders are tests now. The notes line "moved in FW Lite after the delete stays where FieldWorks has it" still holds.
- 12 planted bugs: 11 noticed, 1 (order that FieldWorks changed) has a case now.
- Heads: claude/lab-batch38 9b1c1a336, #385 fbd570d7e. Runs, not awaited: Fork FwLite 53124494982 (normal), Fork everything 53124497522.
- Scripts: b38-cover.py (which lines of a cherry-picked pull request are in claude/everything), b37-gen.py, b38-plants.py.
