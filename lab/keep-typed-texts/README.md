# What people typed in a word that FieldWorks merges (lab, never merge)

December 30, 2026. The harness of `lab/merges-for-older-apps`, example data only. Released is e0dd571c7, mid is dcd091c4e (release 1), new is this branch: `claude/lab-batch27-lane2` at 6fdf4b1a1 with `claude/lab-merges-for-older-apps` and `claude/keep-typed-texts-in-merges`. The setting of #389 is off everywhere.

In every case somebody merges w2(g2a g2b) into w1(g1a g1b) in FieldWorks and combines g2a with g1a.

| Before the merge, in FW Lite, by released, mid or new | FwHeadless of the December 1 release | Now |
| --- | --- | --- |
| types a note in w2 and a gloss of g2a, synced | lost | at w1 and g1a |
| types note, citation form, literal meaning, gloss, definition and a new example, synced | lost | all at w1 and g1a |
| types the same note in w1 and in w2, synced | **lost in both** | once at w1 |
| moves g2b to w3, adds a meaning, synced | g2b back in w1, the new one lost | g2b in w3, the new one in w1 |
| the same, but still offline | lost | lost |

Every app shows the same, new devices, a full replay and old apps updated later are equal, and the second sync is 0/0. The cases in which somebody edits after the merge are as with the setting of #389 alone.

- `results/off.txt`: all 41 cases, at a116a22f0. `off-newest.txt`: the synced ones again, after the last change.
- `results/released.txt`: the synced cases with the FwHeadless of the December 1 release.
- `results/random.txt` (1 to 12) and `random-newest.txt` (13 to 22, after the last change): random histories with updates in between and the setting switched before each sync with FieldWorks. All equal. In 1 and 13 the second sync still had 1 and 2 changes and the third was quiet, exactly as in `lab/merges-for-older-apps`. A second reader ran both again: what the second sync deletes are one and two links, and each of them closes a loop with another link that is still there (`loops.py`). So both are the link loop that `lab/old-beside-new` describes.
- `olderapps.py` has two cases more than in `lab/merges-for-older-apps`, and also shows typed definitions (d) and examples (e).

**All merge tests with the setting off** (`RepeatFieldWorksMergesInCrdt` off in `MergeSyncTestsBase`): what fails there is comments, types of a repeated variant link, a word that FW Lite deleted, two merges in opposite directions with a text there twice, and undo. All of that comes with #389 being off. It found one real gap in the first version, texts when both sides merge, which is fixed.

## All small cases (second reader, December 30)

`AllSmallCases.cs.txt` goes into `FwLiteProjectSync.Tests`. It puts up to 720 histories into one project, all with their own words, and syncs them together. 15 kinds of merges (M) and 19 of edits that are none (N), each with 18 edits in FW Lite and 4 combinations of old texts: 2,448 histories in about 11 minutes. For the merges, the control is liblcm's merge of the same words with FW Lite's edits already there. `switches.patch` adds the switch for running without the change (`PLANT391=99`), with only its texts (98) and the six planted bugs (1 to 6). `compare.py new plain -l` counts.

| | Without | Only the texts | With it |
| --- | --- | --- | --- |
| M: something typed or added is lost, of 1,080 | 282 | 100 | 16 |
| M: differs from the control in any way | 614 | not counted | 281 |
| N16: B had A's headword as an allomorph already, one meaning was moved to B and A deleted, of 72 | 0 | not run | 21 differ |
| N6, N13, N14: merged by hand (all meanings moved, or the example moved and the texts joined), of 216 | 0 | not run | 66 differ, as after a merge |
| the 15 other N, of 1,080 | 0 | not run | 0 |

- The 1,080 merges with a sync that stopped before it saved its snapshot end the same.
- The second sync changed homograph numbers only, because all these words share a few citation forms. With and without the change.
- The random history that lost a meaning (seed 11, history 4, on the branch itself) loses the same one without the change. It needs FieldWorks saved and the snapshot not. Since #180, `MergeInFork` records the merge with its snapshot before the save, and the next sync finishes a recorded merge before it reads the snapshot. Without #180, a failed Send/Receive after the sync is enough.
