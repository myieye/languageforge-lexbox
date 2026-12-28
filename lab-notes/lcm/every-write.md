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

1. **A variant without a type.** FLEx makes it "Unspecified Variant": `MakeVariantOf` for a new one, and `LexEntryChangeHandler.Fixup` for one that lost its last type, when the user goes to another word. FW Lite leaves it without. Matters little: the dictionary settings have a row of their own for "no type". But FLEx changes the word when somebody only looks at it, and that comes back with a sync. **A fault, to do.** Size S, danger low, new edits only. Fix: a wrapper for people's edits like `MiniLcmApiComplexFormDefaultsWrapper`, never in the sync. Base: `claude/variants-dynamic`.
2. **A complex form that loses its last type but keeps components.** The same `Fixup` makes it "Unspecified Complex Form". #290 decided otherwise: its test `SecondComponent_DoesNotReAddARemovedType` lets a removed type stay away. By the principle that is a fault too; decide it together with 1. Size S. If changed, #290 is the place.
3. **The main entry of a variant is deleted.** FLEx keeps an empty link with its type and comment. FW Lite deletes the link. **Different on purpose:** FW Lite can't show a variant of nothing. The type and comment are lost with it.

1 to 3 are strict known failures in `FlexJudgeKnownFailures`, for both ways.

By reading FLEx only, not in a test: changing a word to Phrase adds an empty complex form reference. Still left out on purpose (see the triage). FLEx asks whether to change the homograph writing system when another one becomes the first vernacular one; FW Lite never changes it, which equals the answer no.

## Not compared yet

Most useful first.

- **SaveFile:** where a new picture or sound file goes, its name, and a second file with the same name. The comparison of a new picture uses a file that is already there.
- **UpdatePicture with another file**, and what happens to the old file. Footprint checks only which file it points to.
- **A first lexeme form** for a word that has none, and text typed with markers ("-ing"), which FLEx strips in some dialogs.
- **MergeEntries with combined senses** and with chosen texts.
- **Audio writing systems**, one that is in both lists (2770), a hidden one that is shown again, and one moved to the first place. Font, name and sorting rules of an existing one.
- **Formatting** beyond one named style: several writing systems in one text, links, line breaks. Footprint has some of it for the sync, not compared with FLEx.
- **An edit of an empty text against a missing one:** both are treated as equal, because liblcm reads them as equal. FW Lite's validation refuses empty texts.
- **List items below others:** creating isn't possible in FW Lite; renaming one, and deleting one with others below it (different on purpose), aren't in these tests.
- **Senses:** moving a subsense, deleting one with subsenses. `compare-moves` has the moves.
- **Entries in several complex form references** (B7).
- **FLEx's "Insert Sense" copies the neighbour's grammatical info.** Compared with an empty one, on purpose (#287).

Time on this machine for the comparisons: 3 min 42 s, 2 min 33 s before.
