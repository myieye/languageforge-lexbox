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
- `results/random.txt` (1 to 12) and `random-newest.txt` (13 to 22, after the last change): random histories with updates in between and the setting switched before each sync with FieldWorks. All equal. In 1 and 13 the second sync still had 1 and 2 changes and the third was quiet, exactly as in `lab/merges-for-older-apps`. There that was two links that closed a loop; 13 wasn't looked into again.
- `olderapps.py` has two cases more than in `lab/merges-for-older-apps`, and also shows typed definitions (d) and examples (e).

**All merge tests with the setting off** (`RepeatFieldWorksMergesInCrdt` off in `MergeSyncTestsBase`): what fails there is comments, types of a repeated variant link, a word that FW Lite deleted, two merges in opposite directions with a text there twice, and undo. All of that comes with #389 being off. It found one real gap in the first version, texts when both sides merge, which is fixed.
