# Copied media size (#262) and renamed list items (#263)
## Risks listed for #262, and the answer
- No stored size: accept unless empty (test). Stored 0: only an empty file fits.
- Replaced in FieldWorks: Remote resources accept any length, logged at Information (test).
- Still being written: length measured on the bytes received; refused, taken next time (test).
- Damaged file blocks the folder: copier compares lengths, Put replaces (test).
- Device has the good file, never copies again: Push resends when the folder's length can't be right (test).
- Device already took a damaged one: known limit. Repair was built and taken out (347ad464f): Devin found that two rows can share a file path (SaveFile takes the name of a file that is gone), so repair could overwrite another picture.
- Old app beside new: documented; an old app can still take a damaged file and upload it.
- Empty file: refused unless recorded as empty (tests).
- Names: ._x, .DS_Store, Thumbs.db, desktop.ini ignored; the replaced file may have another name or case: deleted before the move (tests).
- Wrong claimed size would refuse good files: SaveFile always measures (test).
## For an independent reviewer to attack
- Can a pending resource (no RemoteId) ever have a stored size that isn't the length of the good file? Old data, imports, plugins, SetRemoteResourceMetadata.
- Put deletes the old file, then moves the new one. Crash between: no file until a device with it syncs.
- Two devices in one shared folder at once.
- Two rows with one file path (above) also mean that UploadPendingResources can upload the wrong picture. Older fault, read only, not fixed.
- A device's own damaged pending file is still uploaded (deliberate).
## #263
- getLabel looks in options by id. Attack: options with double ids, options not loaded yet, performance with 1,800 domains, other users of MultiSelect.
- Known: Browse filter compares the stored domain code; lists load only when the project opens.
CI green on both heads: #262 347ad464f, #263 919e77240.

## Independent review of #262, #263, and new #265 (Dec 27)
Own risk list, before the notes: good file refused for ever (wrong stored size: no caller ever passed one, old versions measured or stored none, so no); replacement race of two devices (both write a good file, so harmless); stop between delete and move (only a damaged file is lost); pulled stick leaves right length with wrong content (REAL, flush added); empty file of an uploaded picture taken for good (REAL, fixed); source changed during copy (measured on receipt); damaged file on own device still uploaded (known, deliberate); device whose own file is missing never takes it again from the folder (develop too, not changed).
- #262 now f0b4aafa3: 3f81fa499 empty file refused for uploaded ones too; f0b4aafa3 flush before rename (strace only, no test).
- Simulator: scratchpad/rv/sim.py + rv/hold/MediaSim (console app, put it in backend/FwLite). 3 processes, 1 folder, 404 SIGKILLs (154 in the middle of a copy), 620 damaged files in the folder, 16 on devices: 309 of 309 good everywhere else, nothing spread.
- 5 of 3,668 syncs failed: another device was just replacing manifest.json. Older fault, next sync works. Not fixed.
- 9 bugs planted, all noticed. Without the fix 9 of 12 tests fail. Repair code (347ad464f) is really gone.
- Name takeover is REAL, in FW Lite and FieldWorks projects, also uploaded under the wrong id. #238 and #242 don't cure it. Fixed in #265 (claude/new-media-own-name, 3d5ef61d3). One conflict with #262 in AddLocalCopy: length check, then `await MoveToOwnPath`.
- #263 light review: 2 bugs planted, one not noticed (list loads after the word), test added, c9f418376.
- Leftover test data: scratchpad/rv/base2 and base3 (a few GB), can be deleted.
- CI: #263 and #265 green. #262 at f0b4aafa3 red only in the known random WebKit test entries-list.test.ts:441. Devin: #262 and #263 clean; #265 one non-severe finding, declined and described there.

## Risk review of #265 (Dec 27, second agent), now b6937727f, CI green
- Own list, before tests: case and accents (OK, case test added), folders and backslashes (liblcm converts, OK), same name on two devices (Lexbox stores per id, folder sync per id: OK; Send/Receive: still clashes, older limit), download blocked by its own record (never downloaded again anyway, older todo), LexEntryRef, LexReference and reversal recordings missed (FIXED bce3e9a6f), same new file stored again each time (FIXED 4ccb37f62, Devin's declined finding), re-added picture got the id of one deleted by another device (older fault, Devin severe, FIXED b6937727f), saving while somebody types (60 saves, 239 edits, no error), cost (25,000 words, 100,000 recordings: 2 s cold, then 0.1 s).
- Random test: scratchpad/rv265/Rv265Fuzz.cs, put it in backend/Testing/FwHeadless. Needs Postgres on 5433. Real FwHeadless media endpoints over HTTP, 3 devices, 1,000 rounds; FieldWorks projects 666 rounds. 0 wrong. Fix taken out: found within 30 rounds.
- 7 bugs planted, 1 unnoticed at first (only the first audio writing system checked), test added.
- Merge with #262 (f0b4aafa3): one conflict, keep the length check, then the `localPath =` line of #265. 196 media and local sync tests pass, 4 skipped (no multicast here). #238 on top is clean and passes. #238 and #242 conflict with each other in FwDataMiniLcmApi (nothing to do with #265).
- A pending upload whose file is gone blocks all later uploads: Harmony fork #6 covers it.
- Devin once, at 0d9f47aa7. It hasn't read b6937727f.
