# Random edits in FieldWorks, second round

Branch claude/lab-random-lcm, on claude/lab-batch41 and claude/lab-twin-fixes. The findings are those of randomlcm.md.

## Product code

- 53b46eecd: **seed 5187 was ours.** A subsense that was moved in FieldWorks keeps its grammatical info in the old word. If a stem name has that as its default affix, `KeepMsaWithinItsEntry` took it for needed there and gave the sense a copy. LibLCM doesn't count stem names, so it deleted the original through the wrong word, and the old word still listed it in the file. Also on a change of the part of speech and on deleting a meaning of that word. Tests first, and a fixed plan. No change type, stored member or model version.
- 5a41c7cfc: **finding 8.** The newer rule (`MergeSync.WithMergesIntoDeleted`) already keeps the merged words on both sides, also after two merges in a row. Only the count was wrong: the sync reported changes that it didn't make. Snapshots only, nothing else is written.

## Verdicts

| Finding | Verdict |
|---|---|
| 1, info that is gone after a change in FieldWorks | LibLCM alone. Two ways: info made of that of another word (`Components`, which no screen fills, so the test project has none of it now), and a subsense that was moved to another word and then deleted or merged there, or whose part of speech changes. Users can do the second. It damages the file without any sync. |
| 3, subsense without its parent | Meant: FwLite moves only the meaning, and its subsenses stay (`SeparateSubsenses`). Otherwise the move would have to take along meanings that FwLite's user didn't choose, and the change would need to name them. |
| 6, SQL error | LinqToDB's "Mapper has switched to slow mode", when the first link has no headword. What it reads is right. The same as in `SimulatorKnownFailures`. It has a name of its own now, so that real SQL errors still count. |
| 7, default affix of a stem name | LibLCM clears it too: after the same move in FieldWorks, the field can't be cleared any more. |
| InvalidCastException | Fault of the test: it put a plain list item into the lists of parts of speech and entry types. No screen does. |
| 5194 | Semantic domains have no order in FieldWorks. Allowed, as in `TwinRules`. |
| 5274 | No longer fails. |

## Allowed differences, judged

1. Order of translations: accepted, a collection. Semantic domains the same.
2. "(Unknown)" as headword: accepted, as in Twins.
3. Narrowed. Homograph numbers may change, but have to be right. After a delete in FwLite may be gone: what was in it (not its subsenses), references to what is gone, relations with a word that is gone, links that link nothing any more. Everything else is judged as in any other plan.
4. Two texts typed in the same place: accepted. A text typed where a merge puts another one has to be in the joined text.

## Long runs

Not the 2,000 plans that were asked for: 960 different seeds in finished portions (120 of all kinds, 220 with merges, 220 with many FwLite edits, 400 about grammar), 51 minutes of playing without the shortening, which takes as long again. The judge changed between the portions, so none ran with the last one. About 20 groups of failures, so some 10 in an hour with the shortening: 2 of LibLCM (one cause), 2 of the product that were known, the judge or the test for about 9, and those under "Open". The links mix and the second round never ran.

A plan ends now where LibLCM refuses a step: it doesn't take all of it back, and then a meaning is in two words. The sync crashes on such a file (`MergedEntries.Find`, same key twice). Three plans had that. Only seen after a refused step.

CI always runs seeds 1 to 10, which are clean.

## Open

- Seed 52382: `in full; lite pos LexSense8 PartOfSpeech5; move LexSense8 to LexSense11.Senses; sync` creates features in the new word. Probably the copy of the grammatical info, so a gap in the judge: only looked at shortly.
- Seed 52136 (kinds of `grammar`, 20 % in FwLite): `Damaged: MoStemMsa.PartOfSpeech`, not shortened. Look at this one first: another meaning could have got a part of speech.
- Seed 52369: saving in FieldWorks throws `KeyNotFoundException`, before any sync.
- Seed 40025: headwords of components differ from a new import. Not shortened.
- Seed 30109: links to complex forms differ after saving. The short plan is clean, so it depends on random ids.
- Seed 30124: `in full; complex LexEntry6 of LexEntry12; merge LexEntry12 into LexEntry4; merge LexEntry6 into LexEntry9; sync` loses a component. Probably finding 2 (a loop).
- Seeds 30073, `ReversalIndexEntry.Senses`, and 52029, a note typed beside a merge: the second is probably joined.

Kinds of steps for the seeds: 3xxxx `merge LexEntry,merge LexSense,word,pos,complex,variant,field LexEntry.Senses,field LexSense.Senses` with 25 % in FwLite. 4xxxx all, 50 %. 5xxxx `pos,morphtype,swap,split,field LexEntry.Senses,field LexSense.Senses,field LexSense.MorphoSyntaxAnalysis,delete LexSense,merge LexEntry`, 20 %.
