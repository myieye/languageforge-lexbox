# The long tests on batch forty-two (Fork FwLite 53213519491, 327952f73)

The failures were also there before batch forty-two (tried at b26e609ba), except the last one, which didn't come again.

| Test | Cause | State |
| --- | --- | --- |
| `RandomVersionRestoreTests`, seeds 7, 16, 50, 52 of 60 | The test. Since batch forty a picture comes back under a new id when its meaning was deleted, and the test looked for the old id. Now it accepts a new id only for a picture with the same file and caption that is nowhere else. A planted loss of the caption is noticed | Cured, 60 seeds pass |
| `LinkHistoriesTests`, seed 57 of 60 | The test. A device merged a word away and didn't know that a meaning had moved into it, so the meaning was deleted in FW Lite. FieldWorks had taken it out of there, so the sync keeps it (#385), with the variant link that FieldWorks has to it. Both sides agree. The test now demands that link | Cured, 60 seeds pass |
| `RandomHomographSyncTests.OneSyncIsEnough(withMerges: True)`, seed 11 of 20 | **Open.** The ids are random, so the seed alone doesn't bring it back: 20 seeds passed twice here. Nothing typed is concerned, only numbers and order | See below |

**The homograph numbers, from the log.** Before the sync FieldWorks has the group `c`: 69f2=1 2616=2 **0924=3 fe43=3** 137c=4 5d5a=5 6789=6. So two words have the number 3 already, and LibLCM's own `CorrectHomographNumbers` had found nothing to correct in that. FW Lite had merged fe43 into 0924 and deleted 69f2 and 5d5a. After the sync: 2616=1 137c=2 **0924=3 6789=3**. So 0924 lost its place to 137c, and two words share a number again, on both sides. The next sync wouldn't change it. Where to look: how the first pair of equal numbers came about in FieldWorks (a merge there, or a sync that was stopped), and whether `HomographSync` should number a group anew when it has equal numbers. To find it again, give the words ids from the seed, as `RandomVersionRestoreTests` does.

**Left as it is, January 2.** Equal numbers that both sides had at the last sync stay until something changes in that group; `EqualHomographNumbersTests` shows that they are cured then. A cure at every sync was built (138b0addd) and taken out again after an independent reading: real files have equal numbers, so a sync without edits would write, and words with allomorphs of two morph types are in two groups of LibLCM, so their numbers changed at every sync. How seed 11 got equal numbers in spite of its edits isn't known: 2,160 more histories with merges didn't bring it back. The ids of the random test come from the seed now.

**Meanings listed twice, read by an independent agent.** Cured after it: a meaning that only another word lists was taken out of FW Lite. Known limit: who deletes such a doubly listed meaning in FW Lite, or a word that lists one, stops the sync of that project until the file is built again. Nothing is saved then. Before the cure every sync of such a file stopped. Its reading of #437 found nothing.

