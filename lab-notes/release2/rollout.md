# Release 2: rollout page

State of January 1, 2027. Nothing here is merged. `claude/lab-release2-together` is the release in one piece. [What it holds](contents.md). It stands on [release 1](../groundwork.md), and everything that page says about the pipeline, the backup, stopping the apps and restoring a folder counts here too.

It brings custom fields, variants, reversal entries and merging (in FieldWorks projects only) to FW Lite. They are stored as 27 new kinds of changes, which older versions can't read.

## The order: the server first, then the apps
*Release 1 has to be out on the server before this.* On develop or December 1's version, FwHeadless would delete in FieldWorks what it can't read.

1. **The server.** From a project's first sync on, it has changes that only release 2 reads: custom fields, variant types and reversal entries come over from FieldWorks by themselves.
2. **The apps a few days later,** when the checks below stay quiet.

**Not the other way round.** With release 1's server, the first variant that somebody adds in a new app stops the sync of that project with FieldWorks, in both directions, until the server is updated. The message says "Lexbox needs an update before it can sync this project with FieldWorks". Nothing is lost: FW Lite goes on syncing with Lexbox, and after the update everything arrived in the rehearsal.

Waiting until most people have release 1's app isn't needed for safety. It spares them what the next section says.

## Who has an older app
It keeps every change that it doesn't know, and shows it after its update, also offline.
- **Release 1 and develop** show words as before, without variants, custom fields and reversal entries. Their Activity lists such changes by a technical name, like "Json patch variant", with "Preview not available". Editing or deleting such a word there harms nothing: the texts in custom fields stay, and a link to a deleted word goes.
- **Only develop and older:** when FieldWorks merges words, the example sentences of the meanings that were moved disappear in that app (#123). They are there for everybody else, and there again after the update.
- **Everybody, also with an old app:** what somebody adds offline to a word that FieldWorks merges meanwhile goes into the word that stays, also when it arrives after the merge: meanings, examples, pictures, links, notes and custom texts. The server does it with the next sync, so for a moment the new part is gone. Not taken along: a new spelling or part of speech (the history of the deleted word has them), comments on that word, and what comes late for a merge that was synced before release 2. To be safe, sync before merging in FieldWorks.

## Checks before approving the server
The commands are for Tim, with `K` and `$P` from [release 1's page](../groundwork.md). Agents don't touch the cluster.

1. Room, backup, and that no project is syncing: as there.
2. `behind.py`, `locks.py` and `unreadable.py`: as there. Nothing may be listed.
3. The database, in the folder `lab-notes/release2`: `K exec -i deploy/db -- sh -c 'psql -U postgres -d "$POSTGRES_DB"' < checks.sql`
   - Part 1, changes that release 2 doesn't know: must be empty.
   - Part 2, projects with changes that only release 2 knows: empty before the update, unless somebody has a newer app already.
   - Part 3, which app versions wrote something in the last 30 days.
4. FwHeadless has no variable `FwLiteProjectSync__RepeatFieldWorksMergesInCrdt`. Its default is off, and it stays off in this release.

## Checks after it
1. Sync a project that has variants, custom fields and a reversal index. In FieldWorks nothing may change. In FW Lite many changes are normal the first time: Sena-3 had 625 to 627.
2. Sync it again: 0 changes on both sides.
3. In FwHeadless's log, search for "has the custom fields" and "doesn't have the custom fields". Such a project stops until somebody has looked at it, and nothing of it was changed.
4. What release 1's page says about the first days, too. The first opening rebuilds every project once more.

## How to go back
**The server can go back to release 1 at any time until release 3, but it isn't a full way back.** Never go back further than release 1.

- **Every project that release 2 has synced with FieldWorks stops syncing with FieldWorks,** with the message above, until release 2 is back. Part 2 of `checks.sql` lists them. After a day that can be all that are in use. Release 1's server neither removed nor doubled anything of them in FieldWorks.
- **Everything else goes on:** FW Lite syncs with Lexbox, also new and old apps with each other. Projects that release 2 only opened sync with FieldWorks as before, until somebody uses a new app there for a variant or a custom field.
- **So go back only if release 2 does harm,** and repair it quickly. To stop a single project, block it instead.
- How: as on release 1's page, with release 1's tag. A project that was being migrated when release 2 was stopped is no problem this time, because release 1 removes the lock itself.
- **Forward again** brings everything together: what FieldWorks users, old and new apps wrote meanwhile.
- **Apps: don't go back, release a repaired version.** Release 1's app opens a project that release 2 has opened, and can write in it. But what it doesn't know is hidden until the next update.

**A folder from the backup** of before the update, put back under release 2, caught up with the next sync.

## The rehearsal
In a throwaway kind cluster inside GitHub Actions, like for release 1, with the real Lexbox, FwHeadless, Mercurial and Postgres and copies of Sena-3: release 1, this release, release 1, this release. One app stayed on release 1, one on develop, one was updated on its old folder, and one new app was there before the server. The workflow and the tests are on `claude/lab-release2-rehearsal`, which is never merged.

After each step every object was compared between FieldWorks' file, FwHeadless's database, a fresh download and the apps, and every text that had been written was looked for.

- **Run 53158275091: all checks passed,** with the fixes up to 2335bb622 (`claude/lab-release2-rehearsal`, 28c5d866f). What differed is meant to differ and has two causes, looked at line by line: older apps still show the descriptions of semantic domains inside a meaning, which this release doesn't copy there any more (about 180 lines), and in develop's app examples disappear after a merge in FieldWorks (#123, up to 3 lines).
- The run before it, 53147787468, was red only from mistakes in the checks and these differences.
- **Run 53182606779, at cdfeab378,** with the fixes of the evening and the night, and a new step: an offline app adds a gloss, an example, a meaning with an example and a complex form to a word that FieldWorks merges meanwhile. Everything passed, including back to release 1 and forward again, except that step: the gloss and the example were there, the new meaning and the complex form weren't, for each of the three apps. The step's own merge was not like FieldWorks's: it left out the headword, which FieldWorks keeps as an allomorph. Without it the server takes it for meanings that somebody moved by hand, and then a late meaning stays deleted on purpose.
- **Run 53220890508: all 98 checks passed,** at release 1 and 2 with #436 (a2dbc1e57 and 400e2414d), and with a merge as FieldWorks writes it: the headword stays as an allomorph, and links go to the word that is left. An offline app of release 1, one of develop and a new one each added a gloss, an example, a meaning with an example and a complex form to a word that FieldWorks merged meanwhile, the new app after the merge had been synced. All of it is in the remaining word, on both sides, also after going back to release 1 and forward again. 183 to 190 differences were the known ones from above.
- **Run 53235568819: everything passed,** at 69ab65640 and a023a2af2, with #437 and the cure for meanings that a file lists twice. Not in it: the small correction after it, by which a meaning that only another word lists stays (331980a7b and 227b5f9b6).
- The two runs before it, 53194809956 and 53203211410, were red only from mistakes in the script's own merge. The form of the files was checked with FLEx Bridge.

**Not covered:** Windows, Mac and phones; FieldWorks itself opening the result; merges were made in its files as FieldWorks leaves them, not by FieldWorks; large projects; December 1's app; custom fields in examples; comments of users on words; the release pipeline. The web pages stayed release 1's. The cluster has no keyring, so apps had to log in again after a restart.
