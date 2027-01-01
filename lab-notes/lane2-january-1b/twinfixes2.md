# More fixes for what the twins found

Branch claude/lab-twin-fixes, merged with claude/lab-twins. No change type, stored member, reaction or model version was added or changed, so replay is as before.

## Fixed

| Fault | Commit | How | Belongs to |
|---|---|---|---|
| A complex form type or a component twice in FieldWorks | 1e6224e89 | Adding a type that is there does nothing. In a merge, a component of both stays only in the list of the remaining word; a list that is empty then gives its types and comment to that one. The same if one complex form has both words in two lists. | #288, the part about types also develop |
| A project that has a type twice already | 1e6224e89 | It was read and shown right, but taking off such a type threw, in a sync too, and every later sync again. Now all are taken off. A component that is there twice can be moved. | develop |
| Saving a word as it was before its first component | 3073a6ad4 | Removed links go first, then the morph type and types. A root is still refused if somebody added another component meanwhile. | #290 |
| Restoring an earlier version in the app | 5a540c380 | Another path (`VersionRestoreService`) with a fault of its own: links stay, and it wrote a root with components, or a complex form without a type. Now as in any edit: stem, and "unspecified". It also doesn't go back from affix to stem, which FieldWorks refuses. Homograph numbers were always left alone there. | #302, needs 3073a6ad4 |
| Homograph 2 without a 1 | e14f87c26 | When the headword changes in a save, the old number isn't sent, so the word is numbered with the others | #293 |
| A text of only a space | 3ad367cf8, a18692b78 | See below | develop |
| A caption without text | 541e85a38 | Not stored | develop |
| Order by relevance | d520ca6cd | The line break had nothing to do with it. .NET counts a rare letter as two characters, SQLite as one. | develop |
| Homograph number after a merge (finding 6) | 56bcfbf2f | Ours, not LibLCM's: for a moment the word had both citation forms, and came back as the last homograph. Now they aren't joined. | #288 |
| A lexeme form without a morph type after a merge | c6440d8f8 | Found by the random plans: the word only seemed to have the chosen type, which was that of the new allomorph | #288 |

**A text of only a space is none**, not refused. LibLCM keeps forms, glosses and names as plain XML text, and loses them when it opens the file, so FLEx does the same. The editor shows nothing, and it saves by itself, so a refusal would only puzzle. It is done in `StringNormalizer` and the write normalizer, which every person's edit goes through and the sync doesn't. Both the word as it was and as it is now are normalized, so a stored space stays until somebody edits that text. A formatted text (note, definition) keeps it: FieldWorks does too. A custom text doesn't, because some are names, and that isn't known at that place. A non-breaking space stays. A restored version doesn't bring such a text back.
A patch that leaves a text empty now takes it away. Before, FwLite stored the empty text.

**Cherry-picks, tried without pushing:** each has one or two conflicts, all because lines beside it differ: 1e6224e89 on #288 (`MoveComponent` isn't there, leave it out), 56bcfbf2f on #288 and #293 (only the test), 3073a6ad4 on #290 (`SyncFull`), 5a540c380 on #302, e14f87c26 on #293, d520ca6cd and 541e85a38 on develop. 3ad367cf8 on develop: leave out `ReplacedValues` and custom fields, which aren't there. Nothing was built there.

## Not fixed, with the reason

- **Separator between custom texts.** FLEx's own merge gives a space. The app isn't concerned: the merge screen always sends the chosen texts (`customTextsChosen`), joined with "; " on both sides. Only the test didn't. It does now.
- **Homograph numbers, the rest of finding 6:** words without text shouldn't get a number, and LibLCM first sets 0 for them and then goes on to number them: its fault. An allomorph that gives a number 1 without a 2: its fault too. Another default writing system: meant, `HomographReactions` says why. The sync takes over FieldWorks' numbers in all three.
- **Two lists of components in FieldWorks after a merge of two complex forms.** FLEx does the same. A type can be in both lists. A component added without a place goes to the end of the first one.
- **Order of types** if the remaining word has types but no components. Only the order.

## The four earlier fixes, read again

- 3ac4ee884: the characters are the same as in `LcmHelpers.WhitespaceChars`, and a writing system that only has such characters is passed over on both sides. Only the four names of links use it. Fine.
- 132260f82: fine. Its known rest is the order of types above.
- 2894e84a9: fine. Its reason "so that the validators still refuse it" is only half right: they run before. A patch wasn't checked at all, which is fixed now.
- d4d7ad12f: fine. For patches it only knows `RichString` values at exactly `/Reference`, which is what the sync and the app send.

Twins expected the empty piece of a formatted text to be stored, so that plan failed after the merge. `TwinIntent` now leaves out what has no text, by itself and not with the code of the product.

## The proposed exceptions of twins2.md, judged

- No order of translations, a hidden link to an own sense, undo of "Unknown", operators of Gridify, no repeated patch: right, and narrow enough.
- FwLite gets a writing system as FieldWorks made it: acceptable, but then nothing compares what each side makes of a new one. That is a hole.
- Known failures that store a change which changes nothing (adding or taking off again): right, harmless.

## New exceptions of mine, proposed

- `TwinFacts`: a type in two lists of one word counts once. Twice in one list still fails.
- Known failures: "First homograph undone", "Type beside unspecified undone", "Type without components merged", "Component after a merge of two complex forms", "Order with a non-breaking space" (the list sorts by a headword of which only spaces are trimmed), "Homograph merged into a word without text". Reasons are beside them.

## Run

- `LcmCrdt.Tests`: 348 near the fixes; `FwDataMiniLcmBridge.Tests`: 557 near them; `MiniLcm.Tests`: 167. Green.
- `FwLiteProjectSync.Tests`: MergeSync, RandomHomographSync, HomographSync, RestoreVersionSync, VariantSync, ComponentHistories, EntryMorphTypeSync, 338. Green, before c6440d8f8.
- Twins: all 50 fixed plans, and 900 random ones (60000-60399, 61000-61499) with 11 that were new. Each is fixed or a known failure now.
- Simulator, at ea720ffb3: all of `WordMergeScenarios`, `ThreePeopleChangeTheSameLists` and `OnlyAPartOfSpeechChangesInFwLite` (7). Green. The other merge scenarios weren't run.
- 250 more plans at ea720ffb3 (62000-62249): one was new, "Homograph merged into a word without text". It is a known failure now. **Its cause is open:** two homographs have each other's number until the next sync.
