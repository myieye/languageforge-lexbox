# Random edits in FieldWorks, third round

Branch claude/lab-test-strategy, from b98709548. Seeds and kinds are those of lcm2.md.

Product code changed in one commit since then: **beb4e40fc**. No change type, stored member or model version.

## Verdicts

| Finding | Verdict |
|---|---|
| 52136, `MoStemMsa.PartOfSpeech` | The test's. `in untidy; pos LexSense45 none; lite pos LexSense45 PartOfSpeech3; move LexSense45 to LexEntry15.Senses; sync`. The right meaning got the right part of speech. The judge only looked at the words that FwLite edited, and FieldWorks had moved the meaning to another one. Grammatical info is now judged by the meanings that use it: each has to be edited in FwLite. That is stricter than before inside an edited word. 52382 has the same cause. |
| A meaning listed twice | Ours, fixed in beb4e40fc. See below. |
| 40025, headwords differ from a new import | Follows from #3204: a hidden writing system stays in FwLite, and a new import doesn't have it. Headwords are only left out of that comparison if the two lists of writing systems differ. Proposed. |
| 30073 | Clean now: LibLCM refuses a merge, and the plan ends there. Six plans with merges and deletes around a reversal entry were clean too. The old finding isn't explained. |
| 30109 | Open, and random: 2 of 6 runs. `in full; merge LexSense9 into LexSense8; lite delete LexSense10; sync`. Both meanings were components of one word, so LibLCM's merge lists the remaining one twice there. After the sync, the open project sometimes no longer names that complex form at the meaning (`ILexSense.ComplexFormEntries`). The file is right, and 36 reads of it after opening were right. Not known: which step loses it, and whether that is LibLCM's. |
| 52369 | LibLCM's known fault (info of a moved meaning is deleted through the wrong word). The exception came from saving after a step that it had refused. The test no longer counts that. |
| 30124 | LibLCM refuses `complex LexEntry9 of LexEntry4` by itself, so it is most likely the known loop that only a merge can make. |
| 30169, a subsense is gone | The test's. FwLite deleted the whole word, and the judge took it for a deleted meaning, whose subsenses stay. |
| 30201, a gloss typed in FwLite is gone | Known failure, proposed. `in full; move LexSense12 to LexEntry5.Senses; merge LexSense12 into LexSense5; lite text LexSense5.Gloss fr ba; sync`. A combined meaning of another word is only recognized by its examples and pictures. Without them it counts as a text that both sides changed, and FieldWorks' stays. The same if the words are merged first and then the meanings. |

## A meaning listed twice

- LibLCM does it itself if a meaning that is already the last one is added again. It opens such a file and keeps it, also if the second place is in another word or meaning.
- Send/Receive can't bring one: FLEx Bridge writes only one of them when it splits the file. The repair tool alone doesn't always cure it: twice in the same word stays.
- Before the fix each sync of such a file crashed in `MergedEntries.Find`, also the second time. By Send/Receive the file is only built again when something comes in, so FwHeadless could have been stuck until then. That last part is from reading, not tried.
- Now the bridge reads each meaning once, in the word that it is in: entries, links, outlines, rows of glosses and merges. The file isn't changed. Tests: `SenseListedTwiceTests`, in FwDataMiniLcmBridge.Tests and in SyncChecks (four ways).

## Fixed since (nullread.md): an import crashes with InvalidCastException

Seeds 200270 and 200475 of the long run on b98709548. Not fixed here, and not seen again: the shortened plan was clean.

- "Unable to cast System.String to System.Byte[]" in linq2db's `ColumnReader`, so a query gave a null in one row and a text in another. That fits `EntryQueryHelpers.QueryLinkName`, the headword of a link, which is null for a word without any text. It is the same that makes linq2db log "Mapper has switched to slow mode". **Not proven**: the output has only two lines of the stack.
- Both plans link variants. Neither es-419 nor a link to a meaning should matter. If the guess is right, a user's project needs only a link to a word without a text, beside another link. That is allowed in FieldWorks.
- It was seen only in the step Import, which also reads the new project. The sync reads links with the same queries, so it can probably happen there too. Not seen there.
- It depends on what the process has read before, since linq2db keeps its readers. So look for it with many plans in one process, or with a test that reads links with the null first, last and alone, through each query.
- Likely cure: let the query give an empty text instead of null, and turn that back into null in C# in every place that reads links. Then the slow mode should go too. First a test that fails.
- The harness should print the whole stack for a crash in the import.

## Also open

- fl-200000: `in full; lite delete LexEntry12; text LexEntryRef6.Summary en a; sync` reports changes in FwLite and makes none. Only a wrong count, not looked at.
- 52029, a note typed beside a merge.

## Runs

157 plans of the merge mix and 131 of the grammar mix, after the fix and the first two changes of the judge. All groups are in the table above. The fixed plans and seeds 1 to 10 pass.
