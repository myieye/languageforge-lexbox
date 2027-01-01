# Independent reading of 53b46eecd, 5a41c7cfc and eac94216b

State: done. Without each fix its tests fail; with it they pass.

- **53b46eecd (grammatical info of moved subsenses): right.** LibLCM's `CanDeleteIfSenseDeleted` counts the senses of the owning entry, `MoMorphAdhocProhib` (all three of its fields) and `MoMorphSynAnalysis.Components`, and nothing else. The stem name keeps its reference, because the object is moved, not copied.
  - **Found beside it and fixed, test first:** `KeepMsasThatOnlyTextsName` had the same mistake. Steps: two texts name grammatical info that no meaning uses, and a stem name uses it too; then one text's meaning moves to another word. The other text lost its grammatical info. Both places now use one rule, `IsCountedByLiblcm`. The stem name itself still loses its default affix then, as after the same move in FieldWorks.
- **5a41c7cfc (merge into a word that FW Lite deleted): hides nothing that we found.** Only the first diff sees the changed snapshot, and only the deleted word and the deleted merge targets take the texts of FieldWorks. Other meanings, examples, pictures and links stay as at the last sync. New tests: meanings and an example that FW Lite moved out still get edits, a new picture and a deletion of FieldWorks; links and pictures with an edit in another word. Custom fields: read only, no test.
- **eac94216b (invisible characters): right.**
  - Old search records: the index only proposes candidates, and the texts are compared with the words themselves. Old records hold the raw text and the folded one, so they propose at least what they did before. Projects of released versions get a new index anyway, because newer migrations replace the table.
  - U+200C and U+200D at the end matter for how a word looks in some scripts (older Malayalam texts, for example). FieldWorks projects already leave them out of headwords. The stored word keeps them, and a search with or without the joiner finds both words.
  - Time with 30,000 words, median of 15, old (two runs) against new (three runs), in ms: first page 46 to 50 / 70 to 77; page at 20,000 111 to 122 / 133 to 193; place of a word 98 to 129 / 112 to 132; letters 62 to 126 / 126 to 129; search of 2 letters 87 to 107 / 108 to 114; of 3 letters 7 to 8 / 9 to 10. SQLite's `trim` with a list of characters costs that; a literal instead of `char(...)` is no faster.

How to run: `SenseGrammaticalInfoTests`, `MergesForOlderAppsTests`, `SortingTests.InvisibleCharactersAroundAWord_DontChangeItsPlace`.
