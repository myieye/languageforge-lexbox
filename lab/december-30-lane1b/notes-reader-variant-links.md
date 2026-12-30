# Reader of the variant links fix (#284)
My list, written before reading the author's notes:
1. Merge of words / moved meanings: new link made first, old main word deleted, then the old typed ref stays beside the new one.
2. Reuse: an empty ref with "Unspecified" type, hidden, comment in a ws Lite doesn't know, types order, two equal empty refs, ref a person emptied.
3. Comment empty strings / StringCount says "something left" for nothing.
4. Removed link (not a deleted word) after/before the word is deleted: ref stays.
5. Complex ref deleted by removing the last type or component while a type/component is replaced or moved: loses hide, summary, order, primary lexemes.
6. Complex form ref when the component word itself is deleted (path not covered by the second commit).
7. Shared refs (two targets), senses as targets, senses of the deleted word.
8. Variant and complex ref on one word mixed up.
9. Undo in FieldWorks projects opened directly.
10. Repeated syncs; old FwHeadless.
## State 19:20
- Mutants of the first commit: all noticed so far.
- Fault 1 (proved through the sync): a cleared comment keeps an empty ref, StringCount counts it. Fixed 9c8c42282 on #284, merged into #285 (d1b5d6895).
- Replays on CI (25 commits), with fix 52817698284: 23 pass, 5f0db1e9c379 (2 empty complex refs still there) and cdaa868cb260 (sync deletes 15 empty complex refs that FLEx left) fail. Without: all 25 fail, 52817702273.
- So 3cae0635a (complex forms) is taken back: FLEx itself leaves such refs too, and replacing the component of an untyped complex form deletes and remakes the ref.
- The author's run 52814078902 has the same, and FlexJudge Untidy: no edit deletes a variant ref any more.
## Done 19:52
- #284 at 259cbca5f, #285 at 9fd63b0b4, claude/lab-batch28 at 252ac62fe.
- 10 mutants: 9 noticed; "fills a ref that still has a target" wasn't, test added in 259cbca5f.
- EveryEdit (FlexJudge) now deletes a link that is alone in its reference, or Untidy fails.
- VariantReferenceHistoriesTests (lab): 13 pass, 7 fail without the fix. SameEntryEditTests.Senses_Edited: fails without, passes with.
- CI to read: 52825395836 (lab-batch28 at 781f77f5c, one test-only commit behind), 52825399543 (the 25 replays again), 52822987187 (#285).
- An older red on #284 (52814082580): SearchIndexStaysCurrentTests.ASaveReadsTheIndexOnce, not touched here, green in 52822983140.
- Limits: leave both.
- Throwaway branches to delete some day: claude/lab-reader-vl-replays, claude/lab-reader-vl-replays-without.
