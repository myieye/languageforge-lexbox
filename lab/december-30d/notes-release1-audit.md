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
