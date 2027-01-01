**Added in the thirty-ninth batch** (citation forms that somebody types in a word while the other side merges it, and a second reading of what is kept of deleted words). **No migration, no model version, no change type, and nothing that is stored changed:** the next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #288 and the sync | **Cured:** a citation form that one side typed in a word which the other side merged meanwhile was lost. It goes along now: it fills an empty one, and comes after another one, as in FieldWorks' own merge and as between two devices of FW Lite (#407). All 68 cases of who typed, who merged and what was there before are tests |
| #385, third reading | No fault in the code. Tests for what the planted bugs got past: what FW Lite deleted stays deleted wherever FieldWorks moves it, before or after that, and also when somebody in FW Lite moved it on after the delete |
| #385 and #123 | What is moved out of a word keeps its examples when the word is deleted after that in the same sync |
| #385 and a killed sync | A meaning that FW Lite moves back and deletes stays deleted, wherever the real sync was killed before (22 places) |

**Known limits:** When a sync was killed and FieldWorks' data is the same as after a second move, the sync takes it for one, and keeps the part. Those of batch thirty-eight still hold, except the one about citation forms.
