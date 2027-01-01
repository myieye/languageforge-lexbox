# Chains, second part: the judge (January 1, 2027)

Branch `claude/lab-chains`. Goes on from `chains.md`; where the two differ, this one holds. How to run: “Chains” in `backend/FwLite/SyncChecks/README.md`. A copy of the cache with the whole chain is in `/home/user/lane2-cache`.

## 1. Recordings can vanish from FW Lite: yes (open fault of ours)

`Simulator/MovedMediaFolderTests`, with the real FwHeadless, real Send/Receive and a FLEx project. Two tests fail and are skipped with the reason.

Steps:
1. A FLEx user opens the project's properties and chooses another folder for the linked files, outside the project.
2. Send/Receive. The setting `LinkedFilesRootDir` goes along. The files in the repository don't change.
3. Sync in FW Lite.

What happens: every recording and picture in FW Lite is gone, on all devices. Each becomes the link “not found”.

Why: the server looks for the files in that folder, which only exists on the user's computer.
- `MediaFileService.FilesRelativeToHgRepo` finds no folder and returns no files. So every row of the table counts as deleted in FieldWorks (`Revision = 0`).
- `LexboxFwDataMediaAdapter.MediaUriFromPath` gets paths outside the project and finds no row, so FwData reads “not found” for everything. `MediaInUse` therefore thinks that FieldWorks no longer uses the files.
- The rows and the Harmony resources are deleted, and the merge writes “not found” over each recording in FwLite.

If the folder is set back, FLEx's own files come back under new ids (a third test, which passes). **A recording that somebody makes in FW Lite in the meantime doesn't**: it is uploaded, then lost from the word.

Not proven: how often users do this. Our own `ProjectCreationService` says that FieldWorks warns in Send/Receive when the folder isn't the usual one, so it can happen, and it is only a warning. Look it up in FLEx before deciding how urgent it is.

A small cure: the server should always use `LinkedFiles` in the project folder, whatever the setting says. Or at least do no media sync, and keep the links of the last merge, while the folder is elsewhere.

**A file that the table merely lacks is handled.** In a sync, a file in the repository gets a row before the merge. A recording from FwLite gets a row that waits for the file. If there is no row at all (the name of the file isn't valid), `UnresolvedMedia` keeps it out of the synced state, so it isn't taken for deleted. The product's `UnresolvedMediaSyncTests` cover all of that. `UnresolvedMedia` doesn't look at comments of variants, but no screen of FW Lite edits those.
What the first part saw was the test: `FwLiteProject.SaveSyncedState` writes the synced state without `UnresolvedMedia`, which the server does (`PendingMergeService.Start`).

## 2. Homograph numbers on the way back (finding 3): FLEx's own wrong numbers

The three entries of the portion ending 35501684ca9d have no form in the first vernacular writing system. By liblcm's rule their number is 0. FLEx's files have 3, 2 and 1, left from before the forms were taken out. On the way from FLEx the sync puts that right on both sides (the known “corrected”), so FwLite has 0 and rightly brings 0 back. No bug. `RawComparison` now says so itself (“right, and wrong in FLEx”), and only if the whole group of homographs is wrong in FLEx, right after the sync, and in the same order.

## 3. Empty complex form references: ours

FwLite's `AddComplexFormType` makes the reference in FLEx (`AddComplexFormLexEntryRef`). `RemoveComplexFormType` takes out the type and leaves the reference that it made, with nothing in it. Nothing is lost, and FwLite can't see it, but one stays for each time. A small cure: when `RemoveComplexFormType` or the removal of the last component leaves a complex form reference without types, components and comment, delete the reference. The next component or type makes a new one, as it does today.

## 4. The proposed exceptions, judged

| Exception | Verdict |
|---|---|
| `ProjectTables`: older snapshots that only one device keeps | **Replaced.** Everything is compared with a device that keeps every snapshot (a checkpoint after each change). What a device has must be in that, and at each of its checkpoints it must have the snapshot of every object that was the newest one then. The rule caught a planted bug in 18 of 20 seeds; the projected tables alone showed it in about 6. |
| `ProjectTables`: order of texts in a search record | **Narrowed.** `SearchIndex` now checks the eight stored texts exactly: the record has to be the entry's texts in some order, none missing and none left over. Their order is free because the app keeps a record when only the order of senses or writing systems changes, and the index only finds candidates. Only the three columns made from those (headword and two folded ones) are compared without the order of their words. |
| `SearchIndex`: texts in a writing system that FwLite doesn't have | **Replaced.** They must not be in the index, because nobody would see why the entry was found. Before, a text that was left over went unnoticed in any column. |
| `ChainRun`: corrected homograph numbers beside a writing system that came back | **Kept.** Each entry is judged alone: its number was wrong in FLEx, is right now, and the homographs are in the same order. |
| Slow mode of linq2db | **Kept**, counted. It didn't come up in about 400 new plans. The message is “Unable to cast String to Byte[]”: the first row of a query had no value in a computed column, SQLite then gives the column no type, and linq2db expects bytes for it. So it is a null in the first row, nothing is stored wrongly, and the rows are read again more slowly. The query isn't known; `SYNC_CHECKS_ERROR_MESSAGES` now also writes the stack. |
| `TurnRound` starts after step 20 | **Kept.** Step 1 is a merge made in FLEx. FLEx's own project already has it, so no sync ever takes it back there. |
| `ChainKnownFailures` | **Kept**, as an exact list: one finding, one count, at one commit. |

## 5. Many devices

- The device to compare with can't get the order wrong: the test sorts the commits itself (time, counter, id) and gives each a time of its own. `ProjectTables` takes that back before it compares.
- Clocks: all devices have the same time, and the chain's commits come in groups of up to seven with one time. Forms are one of three, so most words are homographs, and the edits of a plan are about 2 to 8 objects.
- A plan is a small project cut out of the chain (about 20 commits and the lists), a device with nothing in it is copied, and edits look up ids instead of reading every entry. 10 to 12 s became 4 s, three at once: about 3000 an hour on the same busy machine, before 900.
- A normal run always uses the short chain, so that it's the same on every machine. For the whole one set `SYNC_CHECKS_DEVICE_CHAIN_STEP=511`.
