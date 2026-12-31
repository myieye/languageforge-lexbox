# Tryout harness (throwaway, never merge)

Uses the combined app the way a person would, and runs the real FieldWorks sync beside it without a Lexbox server.

- `Program.cs`: makes projects and runs sync rounds with `CrdtFwdataProjectSyncService`. Media use a stand-in for the server's file table.
- `scripts/`: `newfarm.sh <name>` makes a project pair, `round.sh <name>` syncs it, `app.sh` starts the app, `fwdiff.py` compares two .fwdata files. Paths in them point at the machine they were written on: change them first.
- `frontend/viewer/tryout/`: Playwright scripts for the scenarios, run with node.

Only generated projects and sena-3. Switch analytics off before starting the app.

## Merging words, with the screens

- `Tryout.dll world ui create|sync|check|show|fw ...` (`WorldCli.cs`): one step at a time, beside two running apps with the folders `worlds/ui/A` and `worlds/ui/B`. Each needs `FwLite__OfferMergingInCrdtProjects=true`.
- `POST /api/test/lab/lab-exchange?db=<srv/lab.sqlite>` syncs an app with the stand-in for the server and tells its screens, as a real sync does.
- `frontend/viewer/tryout/t1.mjs` to `t9.mjs`, with `lib3.mjs`. `TRYOUT_ROOT` needs `media/` (photo.png, photo2.png, tone.wav) and `templates/` (liblcm's NewLangProj.fwdata and lists).
- `lab chosen`: every choice of custom texts, with a sync after each merge. `lab random <seed> <count>`.
- **One process for each folder.** Stopping a loop script leaves its last .NET run going. In the same folder, it writes its snapshot into the next run's world, and that sync then deletes what its CRDT never had: `DeleteChange<ExampleSentence> does not support NewEntity`. `World.Create` now locks the folder.

## A team with an old and a new build

`scripts/t25`: `new.sh up` makes a project with develop's build (a second worktree with `old-build.patch`), `app.sh A old|new up` starts a device, `Tryout.dll serve` stands in for Lexbox's commits (a jsonb column in Postgres). `u0.mjs` to `u5.mjs` are the scenes; `soak.mjs <seed> <rounds>` edits at random on both and in FieldWorks, and updates the old one on the way. `jdiff.py` compares what the two stored.

`Tryout.dll linguist keep|all <seed> <count>` (`LinguistLab.cs`): variants, components, merges, undo, older versions and restores, with FieldWorks beside them.

## Two people by hand

`scripts/t27-by-hand`: `repl.mjs` keeps two browsers open on two running apps, and `p.sh` sends it code (`A` and `B` are the pages, `x('A','B')` exchanges, `lab('sync')` syncs with FieldWorks). It needs t25's `lib.mjs` with the ports of `app.sh`. `wl.txt` works through a word list at random and kills the app, `m5.txt` and `u5.txt` merge and undo with edits made offline.

## Try-out 27: whole tasks with two windows

`scripts/t27`: `start.sh A|B <port>` starts a backend with its own data, `p1.mjs` to `p12.mjs` are the scenes, and `soak.mjs <seed> <steps> <A|B> <code>` lets two windows work at random, with syncs, stalls and kills. `explain.py` tells for each typed text that is gone whether something it belonged to was deleted. `round.sh <A|B> <code>` syncs twice, replays the history and compares app, server, FieldWorks and replay.

**Never sync the app's own database while it is open.** Edits made during the sync end up in its snapshot but not in FieldWorks, and the next sync takes them back. `fwsync.sh` keeps a copy for the server, as FwHeadless does.

## Try-out 29: a FieldWorks project with everything, its sync, and an update

`Tryout.dll seed29 <name>` (`Seed29.cs`) makes 30 words with everything FieldWorks can hold on them; `world <w> fw op29 …` changes lists, fields and writing systems. `scripts/t29`: `new.sh <world> [old]` makes a team, `app.sh A|B|D new|old <data>` starts a device, `repl.mjs` with `p.sh` drives the pages, `fwdiff.py` and `integrity.py` read the raw .fwdata. `soakfw.sh` lets two windows work at random in a FieldWorks project, `round3.sh` does it on two synced devices while FieldWorks edits and syncs, and `killtest.sh` kills the first start after an update. Change the paths in `env.sh` and `lib.mjs` first.

## Try-out 30: a team's week, with files

`scripts/t30`: as t29, with three devices (`app.sh A|B|C`: a manager, an editor, a speaker on a phone) and files: `Tryout.dll serve` takes uploads and gives downloads as FwHeadless does (`LAB_FW` is the FieldWorks project's folder), and an app with `LAB_MEDIA_URL` uses it. `offline-C` in the work folder switches C's network off. `x.sh C A B` syncs devices in that order, `media.py <world>` checks that every picture and recording in use has its file, with the same bytes everywhere.
