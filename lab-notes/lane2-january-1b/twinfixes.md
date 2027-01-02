# Fixes for what the twins found

Branch claude/lab-twin-fixes, from claude/lab-twins at 3802514eb. No change type, stored member, reaction or model version was added or changed, so replay is as before.

## Fixed

| Fault | Commit | How | Belongs to |
|---|---|---|---|
| Invisible characters around the headword in a link | 3ac4ee884 | The query for the name of a link trims the same characters as `LcmHelpers.WhitespaceChars`. Only reading changes. | #338 |
| Order of complex form types after a merge | 132260f82 | `LexEntryMerge` puts those of the remaining word first. | #288 |
| A piece of a formatted text without text | 2894e84a9 | `StringNormalizer` leaves it out when something is written. What is stored already stays until it is edited or synced. | develop, no pull request yet |
| A reference without text | d4d7ad12f | Written as none, for a whole example and for a patch. | develop, no pull request yet |

Cherry-picks: `TwinKnownFailures.cs` isn't on those branches, so remove it there. Otherwise all are clean, except d4d7ad12f on develop: one conflict beside the line for `CustomFields` in `NormalizeExampleSentence`. Builds and tests were not run there.

One order still differs: if the remaining word has types but no components, and the other one has components, FieldWorks projects list the types of the other one first. From reading. It only shows in the order.

## Not fixed, on purpose

- **Link that a merge dropped comes back.** The notes had another cause: `DroppedByMerge` isn't involved. The link stays alive, and neither API shows a link to a meaning of the linking word itself. liblcm deletes it in a merge (`LexEntry.RemoveCrossRefsBetween`), but not in a move. When the meaning leaves, the link is there again, and the next sync writes it to FieldWorks, with a complex form type if the word had none left. Both sides are then equal and stay so. `ALinkToAMeaningThatComesIntoTheLinkingWord_IsHiddenUntilItLeaves` says that on purpose, and now also without a sync between the merge and the move (e8997b5da). The link is what somebody entered, and nothing is lost. Dropping it needs to be remembered for the undo of the merge, which doesn't record links to a meaning, and a move that arrives late would lose its link. Proposed: meant.
- **Homographs, one without a morph type.** liblcm contradicts itself: `CollectHomographs` counts such a word in every group, `UpdateHomographs` only among the stems. Ours follows the second. Copying the first changes a reaction, so it needs a model version, and a word would be in several groups with one number. The sync takes over FieldWorks' numbers, and a second one changes nothing (`RandomHomographSyncTests.OneSyncIsEnough` with words without a morph type). Proposed: a fault of LibLCM.
- **Word without a morph type merged.** A fault of the test: the merge screen already takes the other word's morph type (`merge-plan.ts`, with a test), and `TwinSide.Merge` doesn't, though it says it does what the screen suggests. It needs `if (result.MorphType == Unknown) result.MorphType = source.MorphType`.
- **Semantic domain added twice.** The extra change is harmless, and it does something in two cases: a domain that came with a merge becomes the meaning's own, and a domain that the sync adds survives somebody's late removal. Publications and complex form types do the same.

## Run

All green: the fixed plans and 25 random ones of Twins, the tests near each fix, `MergeSyncTests`, `RandomHomographSyncTests` and `RichTextObjectSyncTests` (198 together), and the 5 `WordMergeScenarios` of the Simulator. The other merge scenarios of the Simulator were cut off after 15 minutes without a result.
