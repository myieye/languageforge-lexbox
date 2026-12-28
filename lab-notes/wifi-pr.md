[Claude, autonomous] Not reviewed by a person yet.

Sync between nearby devices now also carries pictures and recordings. Until now only text travelled, so the other device showed words without their sound and pictures (upstream issue 3040). It stays behind the existing switch for nearby devices.

On top of #262, whose size check, copier and "write to a temporary file, then move" it uses.

## How it works

- After each text sync that worked, the device that joined copies files in the background, one at a time: first its own, which may exist nowhere else, then those it lacks. Text never waits for them.
- `HttpMediaStore` is a second `IMediaStore`, beside the one for USB and shared folders. The routes are on the server that already runs while sharing, behind the same check of the session token, and hold only for the shared project. Nothing new listens.
- Files travel in pieces of 256 KB, each a request of its own. So neither side holds a whole file in memory, a device that leaves or is no longer approved gets nothing more, and a lost connection costs one piece.
- What has arrived stays in a hidden temporary file whose name holds the hash of the expected content, so a copy goes on where it stopped, also after the app was closed. The whole file is checked against its SHA-256 before it counts. Leftovers are removed after a week.
- Nothing permanent changes: no new change types, no stored format.
- **What people see:** in the panel of the device that joined, one line such as “Receiving pictures and audio: 3 of 12”, or that some couldn't be copied and will be tried again. The host shows nothing about files.

Also fixed on the way: `AddLocalCopy` now replaces a local file that is damaged or missing with a good copy (also from a USB folder; #262 kept the damaged one), and opening a picture no longer fails if a nearby device sends it while it is being downloaded from Lexbox.

## What could break

| Risk | What happens | Test |
| --- | --- | --- |
| A device that isn't approved, left, or is from an earlier session | 401 with an empty answer, for lists too | `OnlyAnApprovedDevice_GetsAnything`, all four routes |
| A device that leaves in the middle of a file | Nothing after the current piece | `ADeviceRemovedInTheMiddleOfAFile_GetsAndGivesNothingMore`, both ways |
| An id of another project, a deleted picture, an unknown id | 404, nothing stored | `AFileTheHostedProjectDoesNotUse_IsNeitherGivenNorTaken` |
| Paths in ids, names and hashes | Ids and hashes are parsed, names made safe | `PathsInIdsNamesAndHashes_LeadNowhere` |
| A cut-off, longer or different file, also of the same length | Refused by hash and length; never the local copy, never waiting for upload | `AWrongPiece_NeverBecomesTheFile`, `WhatArrivedButGotDamagedOnTheDisk_IsThrownAwayAndSentAgain` |
| A damaged copy on one side | A good one replaces it. Without a good one it stays where it is and isn't sent | `ADamagedCopy_IsNotTaken_AndAGoodOneReplacesIt`, `ADamagedCopyWithNoGoodOneAround_...` |
| A file is missing here, and a new one took its name (possible before #265) | The good copy gets a name of its own, the new file stays | `ANewRecordingThatTookTheNameOfAMissingOne_IsNotOverwrittenByIt` |
| A file neither device has; different files under one id | Skipped; both keep their own | `AFileThatNeitherDeviceHas_IsSkipped`, `DifferentFilesUnderOneId_StayAsTheyAre` |
| Wi-Fi gone in the middle, app closed | Goes on where it stopped | `WhenTheConnectionBreaks_TheFileGoesOnWhereItStopped`, `AFileCompletelyReceivedJustBeforeTheAppClosed_IsTaken`, and real processes killed at random (below) |
| Files delay or fail the text sync | They run beside it | `TextGoesOnWhileALargeFileIsOnItsWay`, `LeavingInTheMiddleOfAFile_StopsAtOnce` |
| The device's storage fills up | Stops taking files while 100 MB are still free; text and the other direction go on | `WhenTheDeviceIsAlmostFull_...`, `AHostThatIsAlmostFull_StillGivesItsFiles` (the host's answer is faked) |
| An older app on either side | An older host answers 404: text syncs as today, no message. An older device that joins never asks | `AnOlderHost_JustSyncsText` |
| Mobile data or the internet | Files go only to local addresses, over the connection that is already bound to Wi-Fi on Android | `AHostOnTheInternet_GetsNoFiles`; the binding needs a real phone |
| Uploaded twice, or not at all | The upload to Lexbox stays pending on both devices, as with a USB folder | `FilesTravelBothWays_AndTheUploadToLexboxStaysPending` |

**Limits:** new files are at most 10 MB, because the app and Lexbox refuse larger ones. There is no “download only on demand” setting; like the USB folder, this takes every file of the project.

**Tried with the real app:** two FwLiteWeb processes on one computer, with Wi-Fi sync switched on by a local change that isn't in this branch, and sharing started by a helper route, because the test machine has no address the screen offers.

- 70 kills (SIGKILL) at random moments, of either process, with 370 files of up to 9 MB: in 64 of them a file was half received. No wrong or short file ever appeared under an id. In the second run, all 70 files were on both sides at the end and nothing was left over. The first run (300 files) was stopped early, after 31 kills. Both ran at 2c8b2f7d4 or earlier.
- Joining through the real screens: the line counted up while sending and then receiving, disappeared at the end, and all 50 files were the same on both sides. That was at 839157e09.

**Do the tests notice?** At 839157e09, nine bugs were put in one at a time (no hash check, no length check, no token check, no resume, any project id, no replacing of damaged files, text waits for files, internet hosts allowed, deleted pictures given out). `MediaOverWifiTests` failed for each.

## Not tested

- **Two real devices.** Everything ran on one computer over loopback. That leaves real Wi-Fi, Android's binding to Wi-Fi, phones that sleep or put the app in the background, and Windows and macOS.
- Speed over a slow link.

## Known limits

- The person who shares can't see that files are still being copied. If they stop sharing, the rest is copied next time.
- A picture that arrives while its word is open appears after tapping it or opening the word again, as today.
- `docs/site` doesn't mention sync between nearby devices yet, so there was nothing to update.
- **Merging with #265:** both change `AddLocalCopy`. Keep this branch's lines and pass `await OwnedPaths()` as the last argument of `MoveToFreePath`. #179 changes other lines of `LocalSyncJoiner`.

### Review record

| Review | Done | At commit | Result |
| --- | --- | --- | --- |
| Risk agent | no | | Only the author's own list above |
| /polish | no | | |
| /code-review | no | | |
| Devin | yes | 839157e09 | 2 bugs, both fixed in 331e3ecde: repairing a damaged file could overwrite another picture that had taken its name, and a full host gave no files. The fixes haven't been reviewed |
| CodeRabbit | no | | |
| In the combined branch | no | | |

**Changed since the last review:** the two fixes for Devin's findings
**Worth more review:** high. A wrong file would be uploaded to Lexbox for everybody, and besides Devin only the author has read it.

🤖 Generated with [Claude Code](https://claude.com/claude-code)

https://claude.ai/code/session_01AM78WFM4ZcDUDv6jYKnmTa
