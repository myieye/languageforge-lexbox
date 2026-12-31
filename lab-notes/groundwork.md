# Groundwork release: rollout page

State of December 31, 2026. Nothing here is merged. `claude/lab-groundwork-more` holds everything in one piece, for testing and as the pattern for the merge conflicts. It is `claude/lab-groundwork-together` with rows 12 to 15 and the last two commits of #152 added, each in a merge commit of its own, so single ones can be left out. Details and scripts: [groundwork/README.md](groundwork/README.md).

**What it is for:** it prepares every project, once, for new kinds of changes. It also closes several ways to lose data in the sync with FieldWorks. It has no new kind of change itself.

## What is in it, and the order to merge
First release Harmony with its fork pull requests, in this order: 13 (c9671ea), 14 (d5ff1be), 15 (a2748b9), 4 (7c5c3b0), 16 (f2320eb), 2 (a249534), 9 (804c86c), and of 7 only the commit 2b8541e, because its branch builds on 3, which isn't in this release. Then:

| | Pull request, commit | What it does | Conflicts |
| --- | --- | --- | --- |
| 1 | #257 f6147e286, with #130 and #244 | Rebuilds each project once. An app killed while updating a project can open it again | |
| 2 | #299 1d17de19b | A test only | |
| 3 | #123 ed1f779e9 | Example sentences survive when FieldWorks merges words. Migration | `SyncTests.cs` |
| 4 | #269 fd68cbde0 | A link to an unreadable meaning no longer stops an app. Migration | |
| 5 | #152 50586fc77, #159 0bac63384, #180 18c84a530 (with #161) | A failed Send/Receive no longer undoes newer edits. A project closes properly when its writing systems can't be saved | `LcmUi.cs` with #324, keep both |
| 6 | #267 9458a98b7 | Lexbox doesn't merge what it can't read | 4 files |
| 7 | #271 6e4c8b4da, #275 acb6b320f | The Sync dialog answers at once and says what FieldWorks lacks | 4 files |
| 8 | #119 5f29ba847 | A publication or complex form type that was added and deleted between two syncs no longer blocks them | `SyncTests.cs` |
| 9 | #282 263023afc | Faster imports, large saves and deletions | |
| 10 | #324 0894786f8 | A sync stops and names the record when FieldWorks' library could read a dictionary record only in part. Before, the rest looked deleted and was deleted on both sides | 4 files, keep both |
| 11 | #164 149e53139 | Projects that load or close at the same moment no longer break each other | none |
| 12 | #118 5b35d0006 | Deleting a meaning in FW Lite no longer deletes its submeanings, and a link to one of them no longer stops every sync. The same for domains and complex form types | `SyncTests.cs` |
| 13 | #138 95c58c70c, after #118 | A sync no longer hangs when a meaning was moved among its own submeanings. That also held up all other projects, because the server syncs one at a time | none |
| 14 | #158 319ac1661 | A list item or writing system without a name no longer stops the import or every sync | none |
| 15 | #258 ae1290397, after #180, and 913212918 for both together | When FwHeadless is stopped in the middle of a Send/Receive, for example by a deployment, the next sync no longer undoes what FieldWorks users have sent | 4 files; #258 says how |

**Added on `claude/lab-groundwork-faults`, older faults that can stop a project's sync for good.** Today's version has them too. None changes what is stored.

| Fault | Now |
| --- | --- |
| Somebody hides a writing system in FieldWorks | It stays hidden there, and its texts are still synced |
| FW Lite links a meaning as a component while FieldWorks moves it to another word | The link is kept |
| FW Lite turns a component link around, for example from a→b→c to c→a→b | Links are removed before others are added |
| Both sides move the same meaning in FieldWorks | Send/Receive writes its conflict note and goes on |
| Mercurial can't be reached | The sync fails and says so. Before, it reported success with old FieldWorks data |
| A clock that was ahead is corrected | Commits that share a time are sent too (Harmony 2 and 9). Updating Lexbox alone helps devices that sync with it, except apps that report only their newest time |
| A clock finer than Lexbox's database keeps | Commits get whole microseconds (Harmony 7), so everyone orders them alike |
| A reset | Leaves a sign that the next version can see. This version doesn't act on it |

**Release all of it at once.** #267 needs #123 and #180, and #269 and #275 need #267. #324 and #164 don't need each other to be safe, and their order doesn't matter, but both belong in this release: with #324 alone, projects that load at once still fail as today. Rows 12 to 15 store nothing new, and everything else works without them.

## What to deploy first
1. **Lexbox with FwHeadless.** 2. **The apps,** a few days later if nothing is wrong. For this release the other order works too, tested both ways. From the next release on, the server must always come first.

**Update FwHeadless while no project is syncing.** Kubernetes gives a running sync 30 seconds and then stops it, and the version that runs today leaves no trace of where it was. If that hits the moment in which it rebuilds the project's file after a Send/Receive, the next sync undoes what FieldWorks users have just sent. For a project file of 54 MB that was a quarter of the time of a Send/Receive that brings something in. #258 prevents that for its own Send/Receives, not for the last one of the old version. In the log, a running sync has "About to execute sync request" without "Sync job result" or "Sync job failed" after it.

## What users will notice
- **The first opening of a project takes longer, once.** With 21,000 words 34 seconds instead of 3, and up to 460 MB of memory, on a computer with 4 cores. Small projects take a moment. Closing the app in between does no harm.
- During that time a second window of the same app waits. A second copy of the program waits too, but if the rebuild takes longer than 30 seconds, it shows an error ("database is locked"). Trying again works.
- The first sync with FieldWorks takes longer too: 57 instead of 37 seconds at that size.
- **Projects that were stuck because of #119, #118 or #158 sync again by themselves,** with the edits made meanwhile. Tried with a project for each that develop's code couldn't sync. Without #118, a project freed by #119 could be stuck again at once.
- Submeanings of a meaning that was deleted in FW Lite stay in FieldWorks, one level higher.
- Some words that the search had missed are found again.
- Creating a project, or repairing one through `sync-harmony`, while another one syncs no longer fails at random with "Unable to set writing system".
- **A project with a dictionary record that can't be read completely stops syncing,** with a message that names the record and says how to repair it. Edits in FW Lite stay on Lexbox until then, and the first sync after the repair brings them over. Such a project synced before, and lost data without a word. Damaged people, texts, notebook records and styles stop nothing.
- FieldWorks users see `FieldWorks Lite sync` with a short code in the project's history.

## What to watch in the first days
- **App errors in analytics:** "Failed to reconcile model versions" means that a rebuild failed. The project still opens with its old data, and the next start tries again. Look for "database or disk is full" beside it: that is only a device without room, and no reason to stop. If it piles up without that, stop the rollout.
- **FwHeadless's log:** "wasn't merged … which this server can't read" means that somebody uses a newer app than the server. "Failed to migrate database" means that a project can't be opened there.
- **A project that stopped needs no restart.** The next sync after the repair works. An error that passes, such as too little memory, can also give the message about an unreadable record. So sync once more before anybody repairs a file.
- **A full disk on the server:** syncs fail with "disk I/O error", "database or disk is full" or "No space left on device", also in the middle of the first sync. Make room and sync again; nothing has to be repaired. Tested with 12 first syncs.
- **A full disk on somebody's device:** without room for the rebuild the app says nothing, works on with the old data, and rebuilds at the next start with room. If there is no room at all, the project doesn't open and a long technical message contains "database or disk is full". Nothing is lost.
- **FwHeadless's memory and disk:** at most 1.6 of its 2.4 GB in the test. The first sync briefly needs about 450 MB of disk at that size.
- **Failed syncs per day,** compared with the week before.
- **Before the rollout:** search FwHeadless's log for "Project contains a corrupted record". Today's version already prints it, with the record. Each hit whose class belongs to the dictionary (`LexEntry`, `LexSense`, `MoStemAllomorph` and so on) is a project that will stop until somebody repairs it in FieldWorks. Projects that haven't synced lately don't show up. Afterwards, look for "can't be read completely" in the log.
- **Also before:** look for projects whose last merges failed at the end. Today's version writes a merge into its database first and `fw_snapshot.json` last, so theirs is old. Compare that file's time with `SELECT max(DateTime) FROM Commits WHERE json_extract(Metadata, '$.AuthorName') = 'FieldWorks'` in `crdt.sqlite` (both UTC). If the merge is much later, block the project before the update: its next complete sync writes FieldWorks' values over newer edits in FW Lite, once and without a word. Today's version does the same at every try. A date in the future alone means nothing, some device's clock was ahead. A new snapshot (`regenerate-snapshot` at the last commit before the old one, with `preserveAllFieldWorksCommits=true`) should repair it, but nobody has tried that yet, so do it on a copy first.
- **Resets:** neither today's version nor this one notices when a project was reset and got an older backup. The next sync then deletes everything newer in FW Lite, for everybody. So don't restore an older backup of a project that uses FW Lite, and before the update look for project folders that have `fw_snapshot.json` but no `fw` folder: those were reset, and nobody has synced since.
- **Also before:** count change types in production that this version doesn't know, for example from test builds. Such a project would stop syncing with FieldWorks.

## How to go back
- **Not to the version of December 1, the last one with a release tag.** FwHeadless can't open a project any more once this version has opened it ("no such column: c.Hash"). **The app does open it and shows every word, without a warning, but it can't save:** each change fails with that message while the text stays in the field, so it looks saved, and syncing fails too. The cause is a migration that develop has had since December 18, not this release. Nothing is damaged, and the new version still opens the project, unsent edits included. So **for people who come from December 1, repair forwards**, tell them not to start an old copy again, and keep a backup of FwHeadless's project folders from before the rollout.
- **To a build of develop from December 18 or later: works.** It rebuilds each project once more. For FwHeadless, first look for `pending_merge/state.json` and `fw/.hg/unfinished-send-receive` in the project folders and let those projects sync: an older build can't finish either. An app needs 48 seconds and 1.4 GB of memory for 21,000 words, which a phone may not manage.
- **A project that #324 stopped would sync again on an older build, and lose what that build can't read.** Repair such projects first.
- **After a later release with new kinds of changes, never go back to before this one.** FwHeadless would delete in FieldWorks what it can't read.

## Not tested
Phones, Windows and Mac; the deployed service with the real Lexbox; FieldWorks itself opening the result; #258 with a power cut.
