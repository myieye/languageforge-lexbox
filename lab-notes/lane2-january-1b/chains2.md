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

If the folder is set back, FLEx's own files come back under new ids (a third test, which passes). **A recording that somebody makes in FW Lite in the meantime doesn't**: it is uploaded, then lost from the word. From the code, the path that the server writes to FLEx for it is relative to the missing folder, so it can lead through the server's own disk (`FromMediaUri` uses `Path.GetRelativePath`).

Not proven: how often users do this. Our own `ProjectCreationService` says that FieldWorks warns in Send/Receive when the folder isn't the usual one, so it can happen, and it is only a warning. Look it up in FLEx before deciding how urgent it is.

A small cure: the server should always use `LinkedFiles` in the project folder, whatever the setting says. Or at least do no media sync, and keep the links of the last merge, while the folder is elsewhere.

**A file that the table merely lacks is handled.** In a sync, a file in the repository gets a row before the merge. A recording from FwLite gets a row that waits for the file. If there is no row at all (the name of the file isn't valid), `UnresolvedMedia` keeps it out of the synced state, so it isn't taken for deleted. The product's `UnresolvedMediaSyncTests` cover all of that. `UnresolvedMedia` doesn't look at comments of variants, but no screen of FW Lite edits those.
What the first part saw was the test: `FwLiteProject.SaveSyncedState` writes the synced state without `UnresolvedMedia`, which the server does (`PendingMergeService.Start`).

## 2. Homograph numbers on the way back (finding 3): FLEx's own wrong numbers

The three entries of the portion ending 35501684ca9d have no form in the first vernacular writing system. By liblcm's rule their number is 0. FLEx's files have 3, 2 and 1, left from before the forms were taken out. On the way from FLEx the sync puts that right on both sides (the known “corrected”), so FwLite has 0 and rightly brings 0 back. No bug. `RawComparison` now says so itself (“right, and wrong in FLEx”), and only if the whole group of homographs is wrong in FLEx, right after the sync, and in the same order.

## 3. Empty complex form references: ours

FwLite's `AddComplexFormType` makes the reference in FLEx (`AddComplexFormLexEntryRef`). `RemoveComplexFormType` takes out the type and leaves the reference that it made, with nothing in it. Nothing is lost, and FwLite can't see it, but one stays for each time. A small cure: when `RemoveComplexFormType` or the removal of the last component leaves a complex form reference without types, components and comment, delete the reference. The next component or type makes a new one, as it does today.
