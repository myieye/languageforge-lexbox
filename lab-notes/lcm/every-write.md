# Every way of writing, compared with FLEx

Branch `claude/same-edit-every-write`, cut from `claude/lab-lcm-three-together`. Each edit is made three times: with the liblcm calls of FLEx's screens (read from its source, FLEx didn't run), in FW Lite on a FieldWorks project, and in FW Lite on a synced project that is then synced. Every stored property of every object is compared, owners, dates, files and writing systems too.

`SyncChecks/FlexJudge`: `SameEditComparison` (the harness from #178, with the FieldWorks project added), `SameEditTests` (from #178), `SameEntryEditTests` and `SameListEditTests` (new), `EveryWriteTests` (fails for a write that has no comparison and no reason).

"Before": what #178 had. It compared the synced project only.

| Writes | Before | Now | Result |
|---|---|---|---|
| CreateEntry, SetSensePartOfSpeech, MergeEntries | yes | both ways | Known: circumfix parts (3224), emptied feature structure (on purpose) |
| CreateSense, MoveSense, DeleteSense, DeleteEntry | yes | both ways, plus in the middle, reorder, and entries with links | Difference 3 |
| CreateComplexFormComponent | yes | both ways | same |
| CreateExampleSentence, CreatePicture | yes | both ways | same |
| UpdateEntry, UpdateSense | no | composed text, stray and double spaces, cleared texts, a named style, morph type within a family | same |
| UpdateExampleSentence, Move, Delete, AddTranslation, UpdateTranslation, RemoveTranslation | no | yes, also into another sense | same |
| UpdatePicture (caption), MovePicture, DeletePicture | no | yes, also into another sense | same |
| AddPublication, RemovePublication, AddSemanticDomainToSense, RemoveSemanticDomainFromSense | no | yes | same |
| AddComplexFormType, RemoveComplexFormType, MoveComplexFormComponent, DeleteComplexFormComponent | types only when added | yes | Difference 2 |
| CreateVariant, UpdateVariant, DeleteVariant, AddVariantType, RemoveVariantType | no | yes, to an entry and to a sense | Difference 1 |
| Create, Update and Delete of parts of speech, publications, semantic domains, complex form types, variant types; UpdateMorphType | no | yes; deleted ones were in use | same |
| CreateWritingSystem, UpdateWritingSystem (abbreviation), MoveWritingSystem | no | yes, both lists | same |
| Submit... | - | the sync's own form of the writes above, used whenever a comparison syncs | - |

**Left out, with the reason in `EveryWriteTests`:** comments, custom views and plugins (not in FieldWorks); reversal entries and custom fields (only the sync writes them, on FW Lite's side); CreateMorphType and DeleteFile (FieldWorks projects refuse them); the two bulk imports (they call the single writes); UndoMergeEntries (FLEx only has Undo). Homograph numbers belong to lane 1, but the comparisons do check them.

## New differences

1. **A variant without a type. Fixed** in #295 (claude/untyped-variant-like-flex, on `claude/variants-dynamic`), a small wrapper for people's edits.
2. **A complex form that loses its last type but keeps components. Fixed** in #290, in its wrapper. In both, the first real type replaces "Unspecified": different from FLEx on purpose, which keeps both unless the user takes the old one off.
3. **The main entry of a variant is deleted.** FLEx keeps an empty link with its type and comment. FW Lite deletes the link. **Different on purpose:** FW Lite can't show a variant of nothing. The type and comment are lost with it.

4. **The first lexeme form of a word that has none.** FLEx's edit screen makes the word a root (`SetMorphTypeToRoot`), FW Lite a stem, which is what a new word gets in both. **Different on purpose**, very rare.

3 and 4 are strict known failures in `FlexJudgeKnownFailures`, for both ways.

By reading FLEx only, not in a test: changing a word to Phrase adds an empty complex form reference. Still left out on purpose (see the triage). FLEx asks whether to change the homograph writing system when another one becomes the first vernacular one; FW Lite never changes it, which equals the answer no.

## Added on December 28

`SameTextAndFileEditTests`: a saved picture and recording (FieldWorks project only, FwHeadless stores the files of a synced one), the same picture saved twice, a picture that gets another file, a first lexeme form, and edits around formatting. The same as FLEx except 4. `SaveFile` is off the list of writes without a comparison.

## Not compared yet

Most useful first.

- **Two different files of one name:** FLEx asks whether to overwrite the first, FW Lite gives the second a free name. On purpose, not in a test here.
- **Another file for a picture that shares its file with others:** FLEx changes all of them, FW Lite only the edited one. On purpose, by reading only.
- **Typed markers** ("-ness") are read only by the dialog for a new word, in both. Measured once, not kept as a test: 9,324 texts of up to 5 of the characters `a-=~*` and space through liblcm's `MorphServices` and FW Lite's `morph-type-markers.ts`. The same type and form, except "a- -b", which FW Lite makes a circumfix (on purpose) and spaces beside a marker ("- a"), which FW Lite removes and liblcm's `EnsureNoMarkers` keeps. In the edit screen markers stay in the text, in both.
- **MergeEntries with combined senses** and with chosen texts.
- **Writing systems:** one that is in both lists (2770), a hidden one that is shown again, and one moved to the first place. Font, name and sorting rules of an existing one. Audio is only compared for a saved recording.
- **Formatting:** colours, bold, links, a second writing system, line breaks and tabs are compared when the text around them is edited. Not compared: formatting that FW Lite itself adds, except a named style.
- **An edit of an empty text against a missing one:** both are treated as equal, because liblcm reads them as equal. FW Lite's validation refuses empty texts.
- **List items below others:** creating isn't possible in FW Lite; renaming one, and deleting one with others below it (different on purpose), aren't in these tests.
- **Senses:** moving a subsense, deleting one with subsenses. `compare-moves` has the moves.
- **Entries in several complex form references** (B7).
- **FLEx's "Insert Sense" copies the neighbour's grammatical info.** Compared with an empty one, on purpose (#287).

Time on this machine for the comparisons: 3 min 42 s, 2 min 33 s before.
