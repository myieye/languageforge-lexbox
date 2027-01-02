**Added in the forty-second batch** (recordings and pictures when FieldWorks keeps its files in another folder, and what random edits found). **No migration, no model version, no change type.** The next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #436, also on develop | **Cured:** when a FieldWorks user chose another folder for linked files, the next sync took all recordings and pictures out of FW Lite. They stay now, and so do links whose file vanished while FieldWorks still uses it |
| #436 and #415 | **Cured:** the recording of a category or a list was lost when its file vanished |
| #288 | FieldWorks no longer gets a complex form type or a component twice after a merge, and keeps where it shows the complex form. The remaining word keeps its homograph number, the order of its complex form types and the chosen morph type |
| Complex form types that a project has twice, also on develop | **Cured:** taking off such a type failed, in every sync too |
| #290 and #302 | A word can be saved or restored as it was before its first component |
| #293 | A word that gets its old headword back is numbered with its homographs |
| Texts without text, also on develop | A form, gloss or name of only a space counts as none, as in FieldWorks. Captions, references and pieces of formatted text without text aren't stored |
| Custom texts of only a space | No longer stop edits and deletions of their word |
| #338 | Links show no invisible characters around a word |
| Search by relevance, also on develop | The same order in both kinds of projects with rare letters |
| Variant types | Deleting one from the list leaves its links without a type |
| Twins (`SyncChecks/Twins`) | New test: the same random edits in an FW Lite project and, through LibLCM, in a FieldWorks project, compared after every step. What is left and accepted is listed in `TwinKnownFailures.cs` |

**Changed expectation:** one save that takes away all components and all types leaves no type. Before, "Unspecified" stayed.

**Known limits:** two homographs can have each other's number until the next sync after one of them is merged into a word without text. When somebody removes all components of a word while somebody else, offline, adds one, the word has components without a type. Those of batch forty-one still hold.
