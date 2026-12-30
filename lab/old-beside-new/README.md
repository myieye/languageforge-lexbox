# Old apps beside the newest (lab, never merge)

December 30, 2026. Example data only: a made-up FieldWorks project with 14 words.

| Name | Commit | What |
| --- | --- | --- |
| released | e0dd571c7 | develop at the December 1 release (model version 2, Harmony as a package) |
| develop | a4187395b | today's develop, only in the big mixed history |
| mid | dcd091c4e | release 1, claude/lab-groundwork-together (version 3) |
| new | a6b036da8 | claude/lab-batch26-lane2 (version 10) |

**How:** each version runs as a process of its own (a small program on LcmCrdt, FwLiteProjectSync and the wrappers that the screens use), with its own data folder. They exchange changes through the app's own HTTP client with the **real LexBoxApi on a throwaway Postgres**, login included; released or new, as said below. The server's commit code of mid is the released one. FwHeadless is its sync service and snapshot file without Mercurial, media and the forked database. "Equal" compares whole projects: the latest snapshot of every object and every row of every table that the app reads, times cut to microseconds.

## Result per kind of change

Each row is two histories: ordinary edits of the same words meanwhile (text, part of speech, domain, move, links, new and deleted words and meanings), and one full of deletes. Server and FwHeadless are new, as in the documented order. After the exchange the old apps edited the same words again.

| Written by new | Released and mid: sync, keep it, still edit | What their user sees | All new devices and a new download | Released updated to new; mid to new; released to mid to new | Full replay | FieldWorks, second sync |
| --- | --- | --- | --- | --- | --- | --- |
| Variants and variant types: add, edit, delete | yes | nothing of it | equal | equal | equal | 0/0 |
| Merge of two words with a combined meaning | yes | **both words, still editable (see the fault below)** | equal | equal | equal | 0/0 |
| Merge, undone | yes | nothing of it | equal | equal | equal | 0/0 |
| Merge, then the word deleted | yes | both words still there | equal | equal | equal | 0/0 |
| Links to meanings, meaning moved | yes | the link still names the meaning's old word | equal | equal | equal | 0/0 |
| Custom fields and texts, field deleted | yes | nothing of it | equal | equal | equal | 0/0 |
| Reversal entries, reviewed marks | yes | nothing of it | equal | equal | equal | 0/0 |
| Subsenses | yes | ordinary meanings in a flat list | equal | equal | equal | 0/0 |
| Default view, read-only fields, comment on a meaning | yes | the view without the lock, and no default | equal | equal | equal | 0/0 |
| A word saved at once, word list | yes | all of it | equal | equal | equal | 0/0 |
| All of them in one history, with develop too | yes | as above | equal | equal, develop too | equal, also each old app's own | 0/0 (1) |

In the activity list the old apps say "Unknown" for what they can't read. Nothing logs an error. A change that they can't read is kept with the names it had on the wire; its content is the same everywhere.

(1) The first run deleted a variant type that FieldWorks protects. The next sync brings it back, on purpose, so that history had one more change. The rows above use a type of our own.

## The server is still the released one (late.py)

- 29 changes of new came back with the same content, but not byte for byte (2 of 29): Postgres orders the names inside a change. New devices equal each other.
- FwHeadless new: 83/41, then **0/0**. Mid refuses to sync ("needs an update"), then new: 83/41, then **0/0**. Both ends are equal, on the server's side, on the new device and on mid updated to new.
- The released FwHeadless syncs all the same and wrote 2 needless changes here. In this history nothing typed was lost, but that isn't safe in general: see #267. After it, new: 64/5, then 0/0.

## The update stopped halfway (kill.py)

SIGKILL one to three times at random moments, then opened again: released to new 24 runs, 20 stopped before the end; mid to new 14, all stopped. All ended equal to a device that always was new. Cases hit: before the first migration, between migrations and rebuild, and after the rebuild.

## Random histories (randomly.py)

Two released apps, one mid, two new, and the new FwHeadless with merges, combined meanings, subsenses and notes made in FieldWorks: 60 random steps each, with updates in place in the middle. 46 histories with about 1,660 edits by released, mid and new apps, 95 in FieldWorks and 60 updates in place (348 edits were refused, such as one of a word that is gone). **All 46 ended equal** on every device, with FwHeadless, after the updates and after a full replay. In 4 of them the second sync still deleted a link and the third was quiet: each of those links closed a loop, which FieldWorks refuses (`loops.py` shows it).

## Fault: a merge made in FieldWorks no longer reaches older apps

**Smallest history (fwmerge.py):** the server is new. Somebody merges w2 into w1 in FieldWorks and syncs. A person with the released app or with mid still sees w2, with all its meanings, and types a note on it.

- **Result:** the note is on a word that is gone for everyone else. No new app shows it and FieldWorks never gets it. After the person's own update the word disappears with it. It isn't destroyed: it stays in the history, and undoing the merge brings it back. The same holds for the citation form, literal meaning and word form. New meanings, examples, comments and glosses do arrive.
- **Today,** with the released server, the same merge moves the meanings and deletes w2, which every app understands.
- **Cause:** `MergeSync.RepeatInCrdt` (#256) writes only `Merge:Entry` and `Merge:Sense`, which apps before version 4 keep unread. The same goes for a later delete of the merged word (`DeleteWithMerged`).
- **The release order doesn't exclude it.** Server first makes it start on the day the new server is out, and it lasts for each person until they update. `OfferMergingInCrdtProjects` holds back only the merge screen, not this.
- **Way out, tried:** leaving out that one step (returning `(snapshot, fwData, 0)` from `RepeatInCrdt`) gives today's result with all versions: w2 is gone everywhere, all equal, second sync 0/0. So the server needs a switch like the app's, off until older apps are rare. The price is what #256 fixed, as today: what is typed on w2 while FieldWorks merges it goes with it. Writing the moves and the delete in addition would help both, but touches what an undo restores, so it isn't small.
- Not changed here, because when to turn it on is a decision about the rollout.

## Known, not new

- Text typed on a word that somebody merges meanwhile stays with that word (#224). With old apps "meanwhile" lasts until they update.
- Links that together make a loop, made on two devices: FieldWorks refuses one, and the second sync deletes it.
- Released, develop and mid keep times of their own changes finer than the server does (100 ns). New cuts them. No effect seen.

## Not tested

The screens themselves (what a user sees was read through the API that they use), phones, Mercurial, media and pictures, the listener for pushed changes, sync between devices in a local network, plugins, real project sizes, going back a version.

## Run it

`builds`: worktrees `/home/user/wt/obn-{rel,old,mid,new}` at the commits above; `allbuild.sh` copies the three `.txt` sources into each and builds. `pg.sh`, `servers.sh`, `base.py`, then `matrix.py --devices`, `matrix.py all`, `matrix.py --quick --groups`, `late.py`, `fwmerge.py`, `kill.py work/all rel new new1 24`, `randomly.py 1 46`. `typed.py` lists texts that ended on something deleted. All paths are absolute under /tmp/run/obn.

`results/` has the output of the runs. The one-line change that tried the way out: in `RepeatInCrdt`, return early if the environment variable `OBN_NOREPEAT` is set.
