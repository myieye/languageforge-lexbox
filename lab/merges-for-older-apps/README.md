# A merge made in FieldWorks, and apps from before FW Lite could merge (lab, never merge)

December 30, 2026. It uses the harness of `claude/lab-old-beside-new` (`lab/old-beside-new`), example data only. Released is e0dd571c7, mid is dcd091c4e (release 1), new is this branch: `claude/lab-batch26-lane2` at 472efdadd with `claude/merges-for-older-apps` (#389).

In every case somebody merges w2(g2a g2b) into w1(g1a g1b) in FieldWorks and combines g2a with g1a. w4 has a link to w1 and one to g2a. One person, with the released app, mid or new, does something before (synced, or offline) or after. Then everybody syncs, FieldWorks twice more.

## Wanted

| Somebody | Wanted |
| --- | --- |
| does nothing | every app: w2 is gone, its meanings, example and link are at w1 |
| typed on w2 before, synced or offline | the text is at w1. Never on a word that is gone for the others |
| moved a meaning away, added one | it stays where it was moved; the added one is at w1 |
| deletes w1, or the combined meaning, after seeing the merge | all of it is gone. w2 doesn't come back |
| deletes the link that came along | it is gone for all |
| undoes the merge in a new app | w2 is back for all, with its link |
| in each case | new devices, a full replay and an old app updated later are equal; the last sync is 0/0 |

## Got (olderapps.py)

`merge`: only the merge change, the setting on. `A1`: the merge, then in the same commit the moves, new links and the delete. `A2`: the same, and new apps skip what stands behind a merge. `off`: only moves and a delete.

| | merge | A1 | A2 | off |
| --- | --- | --- | --- | --- |
| Nothing | **old apps keep w2** | right | right | right |
| Typed on w2 before, synced | right in new, **old keep w2** | right | right | **lost** |
| Typed on w2 before, offline | hidden with w2 | hidden with w2 | hidden with w2 | **lost** |
| Moved and added a meaning before, synced | right in new | right | right | **move undone, added one lost** |
| The same, offline | right in new | **move undone. Old don't see the added one** | right in new. **Old: both wrong** | **move undone, added one lost** |
| Deleted w1 before, offline | w2 is there | **w2 gone too** | w2 there in new, **gone in old** | **w2 gone too** |
| Typed on w2 after the sync | **note unseen by others** | not possible | not possible | not possible |
| Old app deletes w1 afterwards | w2 comes back; its user still saw it | right | **w2 comes back in new and FieldWorks; its user had seen the merge** | right |
| Old app deletes the combined meaning afterwards | g2a comes back, as above | right | **g2a comes back** | right |
| Old app deletes the link that came along | right | right | **new apps fail: they don't have that link** | right |
| New app deletes w1 afterwards | **old keep both** | **old keep w1** | **old keep w1** | right |
| Undo in a new app | right, old too | **the link stays at w1, in FieldWorks too. Old never get w2 back** | right in new. **Old never get w2 back** | not possible |
| New, replay, old updated, FwHeadless | equal | equal | equal, except the failure above | equal |
| Last sync | 0/0 | 0/0 | 0/0 | 0/0 |

**Decided: off by default, with a setting (#389).** A2 needs a new rule for what a stored commit means, and still gets deletes by older apps wrong. A1 needs no rule, but its undo writes a wrong link to FieldWorks, and the released app has no change that points a link elsewhere. What A1 keeps and off doesn't: texts and meanings that somebody in FW Lite gave w2 since the last sync, and its comments (these from reading the code, not from the harness).

## With #389 (results/)

- `off`: 35 cases, each like the column above and each with the same words, links and texts in every app as after the FwHeadless of the December 1 release (`released`, same cases). So off is today's behavior.
- `on`: the first cases again, like `merge` above; stopped after that.
- `randomly.py 1 25`: 25 random histories with released, mid and new apps and updates in between. The setting changes before each sync with FieldWorks; 25 of those syncs had a new merge, 13 on and 12 off. All ended equal, after a full replay too. In history 1 the second sync still deleted a link and the third was quiet: two links that closed a loop, as in `lab/old-beside-new`.

Not tested: what `lab/old-beside-new` lists, and undo of `Merge:` changes that stand in a project from before the setting was turned off with an older app editing meanwhile, except in the random histories.

## Run it

As in `lab/old-beside-new/README.md`, with the changed `Program.cs.txt` and `Edits.cs.txt` from here and paths under /tmp/run/mfo. `olderapps.py off on released`, and `olderapps.py 1 2` with `prototype-of-a.patch` applied to `claude/lab-batch26-lane2`. `randomly.py 1 25` switches the setting before each sync with FieldWorks.
