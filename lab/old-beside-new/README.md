# Develop, batch 27 and batch 29 side by side (lab, never merge)

December 31, 2026. The program and the first results are described in `first-time.md`. A made-up project with 14 words.

| Name in the scripts | Commit | What |
| --- | --- | --- |
| rel | a4187395b | the fork's develop |
| mid | 0937bfb64 | batch twenty-seven |
| new | cf71a9d75 | batch twenty-nine |

**Result: no difference and nothing lost that develop or batch 27 keeps.** Release builds, the real LexBoxApi of develop or batch 29 on a throwaway Postgres.

**Stored formats:** between batch 27 and 29 no file changed under `LcmCrdt/Changes`, `LcmCrdt/Migrations`, `backend/harmony` or the registration of changes.

| Check | What was compared | Result |
| --- | --- | --- |
| `matrix.py`, 16 kinds of change, each with ordinary edits and with many deletes | two batch 29 devices, one of batch 27 as it is and updated, one of develop updated (also by way of 27), a new download, full replays by all three, second sync with FieldWorks | 32 of 32 equal, second sync 0/0 |
| `across.py`, 10 histories with FieldWorks, written by each version | FwHeadless of one version, then of another | 123 runs, all equal, quiet after |
| `late.py`, the server and FwHeadless are still develop's | 34 changes written by batch 29, then FwHeadless of 29, of 27 then 29, of develop then 29 | same content, all ends equal, no typed text gone |
| `randomly.py 100 16` | 60 random steps on five devices and in FieldWorks, updates in between | 16 of 16 equal, also after a replay |
| `SyncChecks.Upgrade` | projects of six old releases | 42 ran, 42 passed, none skipped |

A device of batch 27 was compared table by table with one of batch 29 without any upgrade, and batch 27 also replayed the history that batch 29 wrote.

In one random history (seed 100) the second sync deleted a link that closes a loop, and the third was quiet. That is the known case.

## What is new since batch 27

- **Variant references that stay (#284).** The main word is deleted: FwHeadless of 29 leaves the reference with its type, as develop does (which can't see variants) and as FieldWorks does. FwHeadless of 27 removes it. No order of versions makes a later sync busy.
  - Restored in FW Lite: 29 fills the empty reference again. If FwHeadless of 27 does the restore after one of 29 deleted, an empty reference stays beside the new one. That needs a server that goes back a version.
  - If somebody wrote a comment on the empty reference in FieldWorks, it stays beside the new one, on purpose.
- **Where an added item lands (#260, #370, #383).** New meanings between two, where one was deleted, before the first, examples, links, pictures, moves, and first places on both sides at once: the same order everywhere, also after replay by 27 and develop. FieldWorks has the same order after FwHeadless of 27 and 29. If only develop's FwHeadless syncs, two new first meanings come out in the other order, equal on all sides.
- **Saves that can be refused (#399).** A refused save and a refused deletion leave no change in the history, and the next save is stored.
- **Texts of a merged word (#391).** Two words are merged in FieldWorks while someone types on the one that goes. With FwHeadless of 29 note, citation form, literal meaning and a new meaning arrive on the other word, whichever app wrote them. With that of 27 or develop they are gone, as before. Apps needn't be updated for it, only the server.

## Limits

- Develop can't open a project file that a newer version upgraded ("FOREIGN KEY constraint failed"). That was so before too: FwHeadless can't go back from 27 or 29 to develop. From 29 to 27 works.
- Deleting a custom field wasn't exercised: the script can't name a field with a space.
- Not tested: the screens, phones, Mercurial, real pictures (only their order and captions), real project data.

## Run it

Worktrees `/home/user/wt/obn-{rel,mid,new}`, sources in `/tmp/run/obn/src`. `build.sh h rel mid new`, `build.sh api rel new`, `pg.sh`, `servers.sh`, `base.py`, `matrix.py --devices`, `matrix.py --groups` (then the groups it leaves out by name, and `all`), `across.py`, `late.py`, `randomly.py`. A worktree behind a symbolic link must be built by its real path, or Harmony's `.editorconfig` isn't found. A process remembers which files it upgraded: never use a device's path twice in one run.
