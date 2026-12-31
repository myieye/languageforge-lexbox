# Try-out 32: two people in the real sync, media, allomorphs, a big project

Tested: claude/lab-batch31-lane3 at a81952959. FieldWorks, Lexbox and phones were not: the FieldWorks sync ran in-process (`CrdtFwdataProjectSyncService`), and a stand-in kept the commits and, new in this round, the media files by the rules of `MediaFileController` and `MediaFileService`. Uploads and downloads went through the app's own code. Desktop 1280 px and phone 390 px, Chromium only.

## Findings

| #   | Finding                                                                                                                                                                                                                    | How bad                                       | On develop                       | Where                                                                                                                                                                                  |
| --- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------- | -------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | A photo is lost for everybody but the person who added it, when a FieldWorks user deletes the last picture that used the same file, and the file, before that person syncs                                                 | data loss, rare                               | yes, from the code               | `LcmMediaService.SaveFile` reuses the id of an identical file; `MediaFileService.SyncMediaFiles` then deletes that id because the file is gone, without looking whether a word uses it |
| 2   | Searching for an allomorph finds nothing and offers "Add to dictionary"; "New word" says "No similar words found"                                                                                                          | misleads, leads to duplicates                 | yes (no allomorphs there at all) | `FwDataMiniLcmApi.cs:1583`, the search looks at the headword, the lexeme form and the glosses                                                                                          |
| 3   | "Remove audio", right below "Replace audio", removes a recording without asking and without Undo. Pictures ask first. In a downloaded project the history can bring it back; in a FieldWorks project only the file is left | annoying                                      | yes                              | `audio-input.svelte:356`                                                                                                                                                               |
| 4   | A picture or recording that its author's device hasn't uploaded yet says "Picture not found" / "File not found" on other devices, as if it were gone                                                                       | small                                         | not checked                      |                                                                                                                                                                                        |
| 5   | A sound or picture file that is changed under the same name outside FW Lite isn't downloaded again by devices that have the old one                                                                                        | small; only if somebody edits the file itself | yes, from the code               | `MediaFileService.SyncMediaFiles` compares names only                                                                                                                                  |
| 6   | Two people who add a part of speech with the same new name at the same time get it twice, also in FieldWorks. From the standard list it is added once                                                                      | small                                         | not checked                      |                                                                                                                                                                                        |

### Steps for 1

1. FieldWorks has a picture `photo2.png` on word X only. Sync. Device B loads that picture.
2. B adds the same photo to word Y and doesn't sync.
3. In FieldWorks, delete the picture on X and its file. Sync.
4. B syncs, then the server.

Y has a picture with a dead id: B sees it, everybody else gets "Picture not found", FieldWorks has a picture without a file, and no later sync repairs it. Not fixed here: a cure has to give B's file a new id when the deletion arrives, or keep the id while a word uses it, which touches the sync. It needs its own branch.

## Worked

- **Two people, one word:** other fields, other languages of a field, parts of speech, domains, meanings, examples, new words, deletions against edits, restoring, with FieldWorks edits of the same words between. For the same text the last one wins, and FieldWorks wins over both. Somebody who is typing is told what they replace; somebody whose word is deleted gets their text to copy. After each round devices, server, full replay and FieldWorks were equal and the next sync 0/0.
- **At random:** three runs, two windows and FieldWorks, 146 texts, none lost without a deletion or a later edit.
- **Media:** recording, uploading, replacing, removing, captions with audio, "Add words" with sound and photo, a kill before the upload, the same file name on two devices, FieldWorks replacing and deleting, a deleted word restored with its files, an undone replacement. Then 8 random rounds: every file the same on the device, the server and in FieldWorks. If two people record the same word, the later recording stays, without a message.
- **Audio turned on by two people at once:** one writing system, both recordings kept.
- **Allomorphs, FieldWorks project:** shown on desktop and phone, added to stems and affixes in one or both scripts; empty, double and wrong-hyphen forms refused with a clear message; an unfinished one kept; still there after a kill; all kept in a merge. Only the wanted objects changed in the file. Changing one isn't possible, as the dialog says beforehand.

## A big project: 30,000 generated words, 33,000 meanings, 66 MB of XML

Four cores that other work was using too.

|                                                   | FieldWorks project | Synced project                                      |
| ------------------------------------------------- | ------------------ | --------------------------------------------------- |
| Open, cold / again                                | 10.9 s / 3.4 s     | 4.6 s / 1.0 s                                       |
| Open on a phone screen                            | 1.7 s (warm)       | 4.3 s (cold)                                        |
| Search, after the last key                        | 1.1 to 3.5 s       | 0.2 to 1.3 s                                        |
| Jump to the middle or the end                     | 0.3 to 0.4 s       | 0.4 to 0.5 s                                        |
| Filter: no part of speech                         | 0.8 s              | not timed                                           |
| Open a word                                       | 0.1 to 0.2 s       | not timed                                           |
| An edit is in the file                            | 0.9 to 1.8 s       | not timed                                           |
| First import by the FieldWorks sync               |                    | 53 s                                                |
| Sync without changes / with 10 words / with 3,000 |                    | 35 s / 38 s / 98 s                                  |
| First download by a device                        |                    | 39 s                                                |
| Device gets 3,000 changes                         |                    | 8.5 s, typing goes on meanwhile (longest key 0.2 s) |

Dashboard and possible duplicates open in under half a second once compared. Eight edits in four seconds while going from word to word were all saved.

## Not tested

FieldWorks itself, Lexbox and FwHeadless as they are deployed, login, WebKit, Firefox, real phones and microphones, large recordings, slow networks, merging in synced projects, adding an allomorph while FieldWorks changes the word.

## Traps

- Chromium without a UTF-8 locale silently ignores a chosen file with é in its name. Start it with `LANG=C.UTF-8`, or give Playwright the bytes.
- `CmPicture.UpdatePicture` doesn't copy a file: do that first, as FieldWorks does.
- The stand-in needs Kestrel's body limit off for a big project, as LexBoxApi has.

Scripts: `tryout32-scripts/`. Apply `harness.patch` to a81952959, then `fresh.sh <world>`, `round.sh <world>`, `media.py <world>`, `msoak.mjs <world> <seed> <rounds> <steps>`, `join.sh` and `bigsync.sh` for the big project. Paths point at the machine they were written on.
