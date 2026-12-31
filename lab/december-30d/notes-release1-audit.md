# What is missing in release 1: audit of the open fixes, December 31

Compared with `claude/lab-groundwork-together` at dcd091c4e: all 312 open pull requests of the lexbox fork and all 20 of the Harmony fork. "Contained" was checked with git, by commit (`merge-base --is-ancestor`) and by content (`git cherry`, and the text for the doubtful ones). Listed is what develop has today and what loses or damages data, or stops a project from syncing for good. Sizes are lines of product code without tests. "Merges" is the result against release 1.

**How strict:** a yes needs a fault that ordinary use reaches, a small and reviewed fix, and nothing that release 1 lacks. FwHeadless can be updated any day without the apps, so a fix that only the server needs can follow within days; that made several a no.

**An important limit of develop:** no screen of FW Lite moves a meaning to another word, creates a writing system, or edits lists. Only plugins and the API do. So faults that need this are rare now, but become common with the merge screens. They must be out before those.

## Yes: on `claude/lab-groundwork-more`

| Fix | What happens to people | How likely | Needs more? | Size and review | Merges |
| --- | --- | --- | --- | --- | --- |
| #118 5b35d0006 | A meaning deleted in Lite takes its submeanings along in FieldWorks, then in Lite too. If somebody linked a word to one of them, every sync fails from then on | Deleting is an everyday step, and Lite doesn't show what is a submeaning | no | 27 lines. Risk agent, Devin, CodeRabbit | `SyncTests.cs`, keep both |
| #138 95c58c70c, on #118 | A meaning moved among its own submeanings: the sync never ends. FwHeadless has one queue, so **no project on the server syncs any more** until it is restarted, and then this one hangs again | Moving a meaning down in a word with submeanings is enough | no | 8 lines. Risk agent, Devin | clean |
| #152, last two commits (4ef8b79e4, 50586fc77) | If the writing systems can't be saved when a project closes, it stays locked, and nobody learns whether the words were saved | Rare | no | 18 lines. Two tests. **The rollout page named 50586fc77, but the branch only had the older commits, through #180** | `LcmUi.cs`, keep both |
| #158 319ac1661 | A writing system or complex form type without a name in FieldWorks stops the import and every sync; a new domain without a name every sync | FieldWorks allows it. The team has already discussed how to treat it, and Tim agreed to this way | no | 42 lines in 16 files. Risk agent, Devin, CodeRabbit | clean |
| #258 ae1290397, after #180 | FwHeadless is stopped in the middle of a Send/Receive: the next one undoes what FieldWorks users have just sent, for everybody. If hg itself is stopped, the project never syncs again | Each deployment, crash or lack of memory can do it; the moment is short for small projects. This release brings a deployment and uses more memory | no | 182 lines in 10 files. Three independent readers with real kills, Devin | 4 files, and one call to place: #258 describes it |

#258 is by far the largest. If the release has to be smaller, leave out that one: it is the last merge commit.

## No, but next: updates of the server alone

| Fix | What happens to people | How likely | Why not now |
| --- | --- | --- | --- |
| **#111** cdf08810f | Changing the part of speech of one meaning changes it for the other meanings of the word that share it in FieldWorks, without a word | **The most common fault on this page.** FieldWorks shares it by default | Merges cleanly and needs nothing else. But 207 lines that write grammar which Lite doesn't show; five severe findings before it was right, and its own record asks for more review. Nothing gets worse by waiting. First in line after this release, with #117 |
| #117 14b9bbd26, on #111 | An edit of only the part of speech reaches FieldWorks users only with the next other edit | Common | Late, not lost. Without #111 it would spread that fault faster |
| #147 b81957cd4 | A part of speech is replaced in Lite and the old one deleted in FieldWorks before the same sync: the new one is lost on both sides | Rare | 28 lines, merges, but wants #111 and #117 first |
| #242 f119a126e | A recording or picture without a path on the server disappears for everybody | Rare | 154 lines, 3 conflicts, changes what every snapshot says |
| #200 959b107bc | The same language added on both sides, or a sync that stopped after adding one: every sync fails | Rare: no screen adds languages, and #180 already covers most stopped syncs | 172 lines, 5 conflicts, and it stops some projects itself |
| #165 d8949e35d | Reordering the components of a complex form changes in FieldWorks under which one it is shown | Now and then | No word or text is lost. 42 lines, merges |
| #155 9fb465407 | The id of an object in a FieldWorks text is damaged in one of five cases | Only texts with such objects | **Stores ids in a new form.** Needs its own look at old apps |
| #238 7a45d15d4 | A photo replaced on one meaning is replaced on others with the same file | Rare | 9 lines, merges; read by two, but small harm |
| #214 3384bd67e, #207 db0f0d2c9 | An admin resets a project to an older backup: the next sync deletes all newer words | Rare, and an admin does it by hand | #214 may refuse projects by mistake. Until then: don't reset a project that uses FW Lite to an older backup |
| #223 7c4598b60 | Layout files deleted in FieldWorks come back | Now and then | An annoyance, no data lost |

## No: they come with moving and merging

| Fix | What happens | Why not now |
| --- | --- | --- |
| #189 ffa50faab, on #138 | A meaning with submeanings moves to another word, and a submeaning is edited before the sync: every sync fails | Needs a move to another word |
| #369 2a6e82aea | An example deleted in FieldWorks while Lite moves its meaning: later every sync fails | The same; 1 of 7,323 tried pairs, and one conflict |
| #385 31e799e71 | A meaning moved into a word that FieldWorks deleted is deleted too | The same; 211 lines that bring back deleted things |
| #371 a26c108e1 | The same, when the move arrives first | Waits for a decision of the owner; left out |
| #153 728f77c37 | Both sides move the same meaning: every Send/Receive fails | The same. One line and harmless; take it with the next server update |
| #171, #243, #292 | A moved meaning loses its part of speech, or words in texts their analysis; an imported derivation step stops the sync | The same; they stand on #111 |
| #245 8180ced27 | A meaning stands in a word twice, and every sync fails | Only a direct call can do it, and #138 covers meanings. Read by nobody else |
| #319, #342, #357, #389, #391 | Faults of merging | develop can't merge words. They stand on new change types |
| #154 8a08582ae | Links that FieldWorks can hold are dropped, and one kind of loop stops every sync | **Needs a model version** |

## No: order only

#260, #370 and #383 (two or many items in the same place change their order, and in rare cases a submeaning its parent), #17 (needs a decision). No text is lost. #260 is the one worth having first.

## No: apps and plugins

| Fix | What happens | Why not now |
| --- | --- | --- |
| #133, #167, #74 | Text typed but not saved is lost on a reload, a failed save, or when the phone closes the app | Common on phones. #133 and #167 are large and change screens; #74 is small, but nobody has reviewed it. First in the next update of the apps |
| #148, #176, #72 | Keyboards with an input method double letters in empty fields; pasted lines are joined; a cancelled edit is saved later | Visible at once. #148 was only tried with simulated keyboards |
| #356 | A save that is stopped halfway leaves half of the edit | Needs Harmony PR 20 |
| #131, #296 | Translations without an id lose edits; a new word with the id of another changes that one | Only plugins, the API and the example project |
| #265, #262 | A new picture gets the file name of a missing one; a damaged file from a USB drive is uploaded | Rare |
| #259, #272 | A correction lands on the wrong form after a swap in FieldWorks | **A new stored format** |
| #122, #187 | A failed download looks like an empty project; a deleted project can't be downloaded again | Nothing is lost, and there is a way round |

## No: Harmony fork

Contained: PRs 4, 13, 14, 15 and 16. The rest, all open:

| Fix | What happens | Why not now |
| --- | --- | --- |
| PR 2 a2495348b (lexbox #188) | A clock was set back: some edits of that device never reach the others, and a later edit of the same thing can stop its syncs | The worst of these. Rare. 182 lines that decide what every device gets, and its record asks for more review. Next release |
| PR 3 af86be32e, PR 7 ff1c24a96 | A device with a wrong clock: its own correction loses, or one side keeps another text | Rare; they stand on PR 2 |
| PR 6 3ca0f8a26 | One file that can't be uploaded holds back all other recordings and pictures of that device | They stay on the device and go later. 48 lines, good for the next release |
| PR 8 261dcac38 | Two links change places in one batch: every sync fails | Found with #168, which isn't out |
| PR 10 f7bce2ef6 | A copied file in a shared folder stops syncing through it | Deleting the file helps |

## Faults without a fix in the fork

**Hiding a writing system in FieldWorks stops every later sync** ("already exists"). It was run on develop (see #200), release 1 has it too, and any FieldWorks user can do it. Only upstream's pull request 3204 fixes it. Showing it again should help (from reading only).

## What was run on the new branch

- The fault of the test, made by hand: develop's code fails three times in a row with "not found in identity map", with more edits on both sides meanwhile. The new code then syncs 1/24, 4/0 and 0/0; both sides are equal, and an app with develop's code reads everything and has the same rows.
- The tester's team (`team3.sh 1 apps`), stuck for four rounds because of a deleted list item: 24/125 and 16/0 after the server's update, then an ordinary round; server, apps and replay equal.
- A writing system, a domain and a complex form type without a name: develop's server fails, the new one syncs 3/0 and 0/0, and the old app reads, edits and sends as before.
- `FwLiteProjectSync.Tests` in four parts, everything but the benchmarks: 360 passed, 5 skipped, none failed. `FwDataMiniLcmBridge.Tests` for deleting, moving, saving and loading: 80. FwHeadless: 25 tests with the real Send/Receive that is stopped, 70 of the sync worker and of changes that the server can't read. Validation and reading of stored changes: 364. `MergeInForkTests`: all 58. `InterruptedSyncTests`: 50 passed and none failed, then my time limit stopped them; CI runs all of them.
- CI on a40b36fbf: Fork FwLite run 52889716019 (the job with the .NET tests is green, the viewer's were still waiting), Fork API run 52889718677 (still waiting when this was written).
- Not run: phones, FieldWorks itself, the deployed service, #258 with a large real project.
- Nothing new is stored: no change type, migration, model version, model class or snapshot format differs from release 1.

## Second reading, December 31, by someone who didn't build it

Read at a40b36fbf before the list above. **All five fixes should go into release 1, #258 too.** One fault found and fixed (913212918), and tests added (that one and b1c0999dc). The branch is at 38505400b.

**`OutdatedMergeTests` doesn't hang. It is slow:** about 60 tests of around 10 seconds each, one after the other, because each one syncs for real several times and #180 waits 2 seconds before a save. A stack taken at the time limit showed the next test at work. All pass here in two parts; of the 32 also tried on dcd091c4e, all pass and take as long (7 minutes instead of 6). Fork API on a40b36fbf ran the whole project: 680 passed in 19 minutes. `InterruptedSyncTests`: slow in the same way, 8 seconds each. 53 of them passed here on the new code, among them every fault, every kill and every Harmony sync; the rest, such as the random sequences, passed in that Fork API run.

**What a kill leaves behind, and what the next sync does.** Read in LfMergeBridge's and Chorus's own code, then compared with the tests.

| FwHeadless is stopped | On disk | Next sync with #258 | Without #258 |
| --- | --- | --- | --- |
| During the first clone (30 real kills of `hg clone`) | Nothing, or a repository without a commit | Removes it and clones, in the same sync | First clones into a folder with another name and fails once |
| After saving, before the commit | Merge only in `.fwdata`; recorded by #180 | Leaves the file alone, sends it | The same |
| After the commit, before the pull arrives in the files | Commits in hg, two heads or one | Counts them, merges or updates | One head: stays out of sight until somebody sends more |
| While hg merges | Two parents | Drops the merge, does it again | **Commits the old file over what came in** |
| While hg updates | A half-done update | Finishes it | **hg refuses every commit from then on** |
| After an update, before `.fwdata` is rebuilt | hg is ahead of the file | Rebuilds | **What came in is undone, for everybody** |
| While `.fwdata` is written | Half a file | Rebuilds | The project can't be opened |
| After the push, before anything is written down | Everything sent | #180 finds the merge in hg | The same |

- The retry after an HTTP error 500 is safe: Chorus has rebuilt the file before it commits a merge, so there is no old file to send.
- **The fault:** when `.fwdata` is empty or cut short and the merge in it wasn't committed, #258 rebuilds the file without the merge. #180 was only told so when the file was missing altogether. If a picture was uncommitted too, that was committed under the merge's id, the merge counted as sent, and the edits from FW Lite were set back everywhere. It takes a damaged disk or a power cut plus a picture, so it is rare. A Harmony sync now also repairs such a file; before, it failed on it.
- **The first run after the update** repairs what the old version left in the bold rows, except one: after a finished update with a whole old file nothing shows that it is old. So **deploy this release while nothing is syncing.** That is on the rollout page now.
- **Going back:** an older build ignores `.hg/unfinished-send-receive`, and then loses what it would lose today. Let those projects sync first, like those with a pending merge. Also on the page now.

**Conflicts:** all five merges done again by git and compared with what was committed (`git show --remerge-diff`). Neither side lost a line; the only new code is the call in `SetupFwData`, where the fault was.

**Planted bugs:** eight, one at a time, in the recovery, in the two conflicts and in the retry. Noticed: a Harmony sync that recovers although it should leave a pending merge alone (by a test extended here), commits that were pulled and aren't counted, a replaced file that isn't written down, and a retry without the merge's message. The one in `LcmUi.cs` (an error in saving the writing systems is forgotten) wasn't run; by reading, `FwDataFactorySaveTests` catches it. **Three went unnoticed** and have tests now, tried with each of them: a Send/Receive that failed leaves no trace, an outdated merge skips the recovery, and the trace stays after a recovery, so that every later one throws away what isn't committed.

**Is #258 worth its risk? Yes.** With a project file of 54 MB a Send/Receive that brings something in took 17 and 31 seconds here, and for 5 and 7 of them, a quarter, a kill undoes what came in. Kubernetes waits 30 seconds, so a deployment stops such a sync for certain. Stopped in that moment, the next Send/Receive without #258 undid all 6 edits that had just come in, without a message. With #258 it kept all 6, after a rebuild of 6 seconds. How often a deployment meets a sync can't be seen from here. The recovery only does something when there is a trace of a stop, and its worst outcome is a merge that is done again. It adds one short question to hg to an ordinary sync.

- **#118: yes.** An everyday deletion loses submeanings today, and the change is small.
- **#138: yes.** Eight lines against a sync that never ends and holds up every project.
- **#152: yes.** It only acts when saving has already failed.
- **#158: yes.** It only relaxes checks, and nothing that worked before is stored differently.

**#111: no for this release, yes for the first server update after it.** It merges without a conflict on top of this branch (scratch branch `claude/lab-try-111-on-groundwork`, never to be merged), and there all .NET tests of Fork FwLite pass, sync tests included (run 52896925400). It needs nothing from outside. **It doesn't need #117 either:** #180 sends whatever was saved and no longer asks for the count, so with release 1 an edit of only the part of speech already reaches FieldWorks users at once. That also means that the fault of #111 spreads sooner than today, so it shouldn't wait long. Against it now: it writes grammar that nobody sees in FW Lite, FieldWorks itself has never opened its result, and a fault in it couldn't be told from one of the other 14 rows. FwHeadless can get it alone, days later.

**CI on the final head 38505400b:** Fork FwLite run 52903524801 and Fork API run 52903527993 were started once and were still waiting when this was written. On a40b36fbf both are green.
