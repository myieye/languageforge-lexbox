# Waves

State of January 1, 2027. L is the lexbox fork, H the Harmony fork. "Skim" means: the reviews of the agents and green tests are probably enough. Inside a wave the order is free, except where "after" says so.

**Releases 1 and 2 come first, each as one branch** that was tested and rehearsed as a whole. Don't merge their pull requests one by one: that gives other code than what was tested. Use the pull requests for reading.

**Waves A to M and release 3 are what #149 has beyond release 2.** They are listed so that somebody can read and take them in parts. Or let an agent cut such a part from #149, where all conflicts are solved already, and compare it with the pull requests. For big parts I would do that.

**About the conflicts.** The tables come from `rehearse.py`: git only, nothing was built. Each counts what git reports when only this wave is merged onto release 2. "All waves so far" is the count when every wave before it is in as well, and is an upper limit, because the script keeps both sides of a conflict instead of solving it. "Solved in" names merges below #149 that joined the branch and changed that file by hand. Where it says "final state", take the file from `claude/lab-batch42`. Translation files are not listed: keep both sides, then run `pnpm i18n:extract`.

## Release 1: groundwork (model version 3)

Branch `claude/lab-release1-media`, which becomes `claude/lab-groundwork-together` once its checks are green. The page for the day is `lab-notes/groundwork.md` there, and `lab-notes/groundwork/contents.md` lists what it holds.

- **Harmony first:** the order is on that page.
- **Brings:** every project is ready for new kinds of changes. A failed sync no longer undoes newer edits, a FieldWorks file that can be read only in part no longer loses data, and about ten faults that stopped a project's sync for good are gone. Pictures stay when a FieldWorks user keeps them in another folder.
- **Read closely:** L257, L180, L267, L324, L258, L436, H2, H14, H16. **Stored:** two migrations of the app's database (L123, L269) and one full rebuild of each project.
- **Before it goes out:** search the server's log for "Project contains a corrupted record". Each hit in the dictionary is a project that will stop until somebody repairs it.
- **Pull requests in it:** L130, L244, L257, L299, L123, L269, L152, L159, L180, L267, L271, L275, L119, L282, L164, L324, L160, L118, L138, L158, L258, L436, L431.

<!-- conflicts:1 -->
<!-- end -->

## Release 2: links, variants, merging, custom fields, reversal entries (model versions 4 to 6)

Branch `claude/lab-release2-together`, on top of release 1. The page for the day is `lab-notes/release2/rollout.md` there, and `lab-notes/release2/contents.md` says what is in, what is out and why.

- **Not before release 1 is on the server.** Server first, then the apps.
- **Brings:** what FieldWorks users miss most in FW Lite. Merging is offered in FieldWorks projects only.
- **Read closely:** first the stored types, which can't change any more: L281, L284, L288, L202, L314, L233. Then what writes to FieldWorks: L283, L222, L293, L385, L391. Then what writes by itself: L407.
- **Skim:** L305, L285, L319, L219, L310, L388, L392.
- **Pull requests in it:** L133, L189, L111, L171, L243, L217, L281, L283, L305, L284, L285, L288, L319, L342, L357, L293, L298, L362, L202, L203, L222, L314, L303, L219, L233, L310, L389, L391, L388, L392, L417, L407, L385, L408, L369.

<!-- conflicts:2 -->
<!-- end -->

## A. Steady tests

L139, L237, L179, L264, L364.

- **Brings:** red runs that mean something. L139 stops two test files that fail at random in WebKit; 22 of the pull requests here are red only because of them. L179 cures a test that fails at random and is the reason why L190 is red.
- **Read closely:** nothing. L179 and L364 change a few lines of the app.
- **Skim:** the rest.
- **New since December 30:** L386, L402, L405: the demo project and test data.

<!-- conflicts:A -->
**Tried:** 5 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->

## B. Screens and names

L134 and L135 first, then L183, L184, L306, L190, L194, L196, L204, L208, L218, L225, L247, L270, L274, L322, L326, L338, L346, L353, L361, L157, L174, L261, L323, L327, L343.

- **Brings:** names for screen readers, fields that follow the view, fonts from FieldWorks, a clearer home page, adding parts of speech, a tree for semantic domains, the app in the device's language, buttons for special letters.
- **Read closely:** L157 (writes list items to FieldWorks), L218 (loads the whole home page anew).
- **Skim:** the rest. A person should see the wording of L327 and L346.
- **After:** L261 after L174, L306 after L184.
- **New since December 30:** L366, L377 (right to left), L367, L368, L381, L382, L384, L387, L393 to L396, L401, L404, L412, L413, L421, L424, L426, L428, L429, L432 to L434: small faults, screen readers, large text. L195 and L226 finish the variants of release 2. L376, the standard for button labels, comes at the very end of everything.

<!-- conflicts:B -->
**Tried:** 27 merges into `develop`, 11 with conflicts, in 26 files. After all waves so far: 11 with conflicts, in 27 files. Only in translations: L218, L261.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L184 | `DictionaryEntry.svelte`, `EntryRow.svelte`, `writing-system-service.svelte.ts` (8b1f49275) | 3 |
| L196 | `DictionaryEntry.svelte`, `Headwords.svelte`, `multi-ws-input.svelte`, `ws-input.svelte`, `EntryRow.svelte`, `SenseRow.svelte` and 1 more (cd75f9077) | 7 |
| L208 | `ShadcnProjectView.svelte` (22cb606a6) | 1 |
| L346 | `PreferenceKey.cs`, `HomeView.svelte`, `PreferenceKey.ts` (92b90f3c1) | 3 |
| L353 | `DotnetProjectView.test.ts` (fcede5134) | 1 |
| L361 | `EntryEditorPrimitive.svelte` (final state) | 1 |
| L157 | `index.ts` (final state) | 2 |
| L174 | `index.md`, `SenseEditorPrimitive.svelte` (a3346a93d); `select.svelte` (09e4e02fd) | 3 |
| L323 | `index.ts` (ade11f81a) | 1 |
| L327 | `App.svelte` (final state); `HomeView.svelte` (7bbe2da12) | 2 |
| L343 | `EntryOrSensePicker.svelte` (4b78eba9e); `NewEntryDialog.svelte`, `BrowseView.svelte` (7738e14aa) | 3 |
<!-- end -->

## C. Search and the word list

In this order: L124, L125, L126, L127, L192, L162, L191, L301, L352. Any time: L239, L198, then L232, L201.

- **Brings:** search in definitions and examples, a list that says what a filter hides, jumping to a letter, sorting by gloss, a fast filter for parts of speech, a readable history.
- **Read closely:** L125 and L192. **Stored:** L125 makes the search index of every project again.
- **Skim:** L239, L201, L232, L126.
- **New since December 30:** L321, L325, L397, L398 (custom fields, notes and more in search and filters; L321 makes the search table again), L418, L422.

<!-- conflicts:C -->
**Tried:** 13 merges into `develop`, 2 with conflicts, in 4 files. After all waves so far: 9 with conflicts, in 34 files. Only in translations: L198.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L352 | `BrowseView.svelte`, `EntryView.svelte` (cc4c6b2c7); `EntriesList.svelte` (ed4438f29) | 4 |
| L239 | `EntryFilterMapProvider.cs` (eaebb0e0e) | 1 |
<!-- end -->

## D. Typing and saving

**Harmony first:** H20, best with H3 from wave E. Then L133, L277, L167, L185, L186, L354 in this order; L148 before L345; L356, L351, L347, L350, L358, L359, L278, L279, L221, L176 any time.

- **Brings:** nothing typed gets lost: when leaving a page, closing the app, or when somebody else edits the same word. Undo keeps working in formatted text.
- **Read closely:** L133, L277, L356, L148, H20.
- **Skim:** L221, L278, L279, L347, L350, L359.
- L351, L356 and L358 were still changing on December 30.
- **New since December 30:** L390, L400, L427 after L167; L399, L419, L435. L133 is in release 2. **Read closely:** L399 and L427. L371 in wave F needs a decision.

<!-- conflicts:D -->
**Tried:** 18 merges into `develop`, 6 with conflicts, in 12 files. After all waves so far: 9 with conflicts, in 35 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L133 | `lcm-rich-text-editor.svelte` (1be6b82c7) | 3 |
| L167 | `EntryView.svelte` (1be6b82c7) | 7 |
| L185 | `autosave.svelte.test.ts`, `EntryView.svelte` (dadb6486d); `autosave.svelte.ts` (b68cca35c) | 3 |
| L354 | `in-memory-demo-api.ts` (7cb2d319a) | 6 |
| L176 | `lcm-rich-text-editor.svelte` (63c70c19d) | 1 |
| L351 | `NewEntryDialog.svelte`, `new-entry-morph-type.svelte.ts` (57ac7cb4a); `EntryEditor.svelte` (35f1a3c4e); `EntryView.svelte` (96d8c5da9); `focus-after-delete.test.ts` (final state) | 9 |
<!-- end -->

## E. Sending and receiving

**Harmony first:** H2, H3, H7, H9 (one stack), H6, H10, H11, H12. H3 must not go out without H2. H10 and H12 add the same tests: keep one set.
**Then:** L188 (with the new package only an update and three tests), L156, L107, L166, L348; L266, L344; L181 (holds L187); L320 with the fix from problems.md; L122, L160, L170, L199, L172, L173, L175, L236, L300.

- **Brings:** edits that never reached another device now do. The app says whether your work was sent, and why not.
- **Read closely:** H2, H3, L156, L181. **Server migration:** L266 adds an index on the table of commits. L344 lets servers start together when several migrations wait; have it in the same release.
- **Skim:** L160, L172, L173, L175, H6, H11, H12.
- **New since December 30:** L425, L430 (speed), H22. H2, H9 and L160 are in release 1.

<!-- conflicts:E -->
**Tried:** 19 merges into `develop`, 3 with conflicts, in 5 files. After all waves so far: 9 with conflicts, in 19 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L199 | `SyncService.cs` (e56e2c7be) | 2 |
| L172 | `LcmMediaService.cs` (fd92ea6ab) | 1 |
| L173 | `how-sync-works.mdx`, `sync-dialog.test.ts`, `SyncDialogHost.svelte` (d2127613d) | 3 |
<!-- end -->

## F. Meanings keep their grammar in FieldWorks

L118, L138, L189, then L111, L117, L171, L243, L287, L292 (a stack). Any time: L147, L245, L131, L153. L260 after L138.

- **Brings:** moving, deleting or changing a meaning in FW Lite no longer damages its neighbours, subsenses or texts in FieldWorks. One endless sync is gone (L138).
- **Read closely:** L111, L171, L243, L189, L131. They write data that FW Lite users can't see.
- **Skim:** L117, L245, L153, L292.
- L171 and L243 go together.
- **New since December 30:** L370, L383, L371. L371 makes an exception to "a delete wins": decide that first. L111, L118, L138, L171, L189 and L243 are in the releases.

<!-- conflicts:F -->
**Tried:** 14 merges into `develop`, 3 with conflicts, in 3 files. After all waves so far: 5 with conflicts, in 7 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L171 | `FwDataMiniLcmApi.cs` (584afe219) | 1 |
| L243 | `FwDataMiniLcmApi.cs` (584afe219) | 1 |
| L245 | `FwDataMiniLcmApi.cs` (final state) | 2 |
<!-- end -->

## G. FieldWorks projects as FieldWorks makes them

L155, L158, L165 then L289, L193 then L290, L291, L294 then L337, L200 then L297, L235, L238, L263, L217, L296.

- **Brings:** new words, affixes and complex forms look like those made in FieldWorks. Syncs stop failing on names, writing systems and pictures that one side knows differently.
- **Read closely:** L193, L200, L238, L165. **Stored:** L217 stores less on each meaning. That is easy now and hard to change after a release.
- **Skim:** L155, L291, L294, L337, L235, L263.
- **New since December 30:** L409, L420. L158 and L217 are in the releases.

<!-- conflicts:G -->
**Tried:** 16 merges into `develop`, 1 with conflicts, in 1 files. After all waves so far: 8 with conflicts, in 20 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L291 | `UpdateEntryTests.cs` (04629aec2) | 1 |
<!-- end -->

## H. Restoring words, and a sync that survives trouble

**After release 1 is merged.** L143, then L144, then L231 and L302. L258, L242, L223, L214 with L207. L259, then L272.

- **Brings:** a deleted word can be restored, and one change can be undone, from the history. The server keeps what FieldWorks users sent when it is stopped in the middle.
- **Read closely:** L143, L214, L258, L272. **Stored:** L259 adds a note to commits; it can't change later, and the server goes first.
- **Skim:** L231, L207, L144.
- The warning of L207 still says that newer words are deleted. With L214 the sync is refused instead, so it needs new words.
- **New since December 30:** L380, L406. L258 is in release 1.

<!-- conflicts:H -->
**Tried:** 11 merges into `develop`, 4 with conflicts, in 13 files. After all waves so far: 10 with conflicts, in 47 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L223 | `AGENTS.md`, `SendReceiveHelpers.cs`, `SyncHostedService.cs` (344491814) | 2 |
| L214 | `ProjectDeletionService.cs`, `ProjectDeletionServiceTests.cs` (final state); `fwheadless-merge.md` (344491814) | 3 |
| L259 | `MiniLcmRepository.cs` (09eaa0406) | 3 |
| L272 | `PendingMergeService.cs`, `SyncHostedService.cs`, `CrdtFwdataProjectSyncService.cs`, `ProjectSnapshotService.cs`, `SyncSimulation.cs`, `SyncWorkerTestHarness.cs` (c7bc89eed) | 8 |
<!-- end -->

## I. Sound and pictures

L240, L248, L262, L265, then L276. L251 after L183 (wave B), then L254. L197 after L200 (wave G).

- **Brings:** turning on audio in the app, recordings inside the field they belong to, sharing media over Wi-Fi.
- **Read closely:** L197 and L254 (both write to FieldWorks), L276.
- **Skim:** L240, L248.
- **New since December 30:** L403, L414, L415, L423. **Read closely:** L415 decides which files the server deletes.

<!-- conflicts:I -->
**Tried:** 8 merges into `develop`, 4 with conflicts, in 7 files. After all waves so far: 5 with conflicts, in 23 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L251 | `DialogsProvider.svelte`, `dialogs-service.ts` (545eb6864); `AudioDialog.svelte` (700992307) | 5 |
| L254 | `DialogsProvider.svelte`, `dialogs-service.ts` (1f83d6ae9) | 5 |
| L265 | `LcmMediaService.cs` (130a47572) | 1 |
| L276 | `LcmMediaService.cs` (8be2f1763) | 2 |
<!-- end -->

## J. Other ways in: web API, Paratext, plugins, new projects, allomorphs

L181 (wave E), then L227, L228, L230, L229. L220, L336, L331 any time. L328, L329, L360 in this order.

- **Brings:** the Paratext extension picks the right dictionary and gets readable errors. Allomorphs can be seen and added. A dictionary can start without FieldWorks (beta).
- **Read closely:** L227 (a mistake writes to the wrong dictionary, and no test covers the extension), L329 (writes to FieldWorks), L336.
- **Skim:** L229, L230, L328.
- L228 refuses requests that were accepted before.
- **New since December 30:** L410, L416.

<!-- conflicts:J -->
**Tried:** 10 merges into `develop`, 2 with conflicts, in 5 files. After all waves so far: 5 with conflicts, in 27 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L220 | `integrations.md` (1e6d4e079); `lexicon-picker.tsx`, `select-lexicon.web-view.tsx` (final state); `main.ts` (f6ca0fbe6) | 4 |
| L331 | `index.md` (77aeb09f8) | 11 |
<!-- end -->

## K. Accounts and links to join a project (lexbox.org only)

L311, L312, L315, L317, one after another.

- **Brings:** people come back to the page they started on after registering. L315 and L317 are switched off.
- **Read closely:** L315 and L317 in full. **Server migration:** L315 adds three tables. L344 has to be in the same release.
- **Skim:** L311, L312.
- **New since December 30:** L372, L378.

<!-- conflicts:K -->
**Tried:** 4 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 1 with conflicts, in 1 files.
<!-- end -->

## M. The page for adding words

L365, then L373, L374, L375, L379.

- **Brings:** a page for adding words by voice, photo or typing, and going through a word list. With search and restoring, it is what people will see most.
- **Needs:** L193, L174 and L254 with what is below it. The base branch `claude/add-words-needs` has exactly these.
- **Read closely:** L365. It must never lose a word.
- These replace L316, L349 and L355, which contain all of #149. Cures that were made on #149 later (batches thirty-six to forty) may be missing here: compare the folder with #149.

<!-- conflicts:M -->
<!-- end -->

## Release 3: reviewed mark, subsenses, default views (model versions 7 to 10)

L304, L309, L363 (7), L308 (8), L333, L334 (9), L340, L341 (10). Server first.

- **Brings:** checking other people's work, numbers of subsenses as in FieldWorks, one view for the whole team.
- **Read closely:** L304, L308, L333, L340: all four are stored for good.
- **Skim:** L309, L334, L341, L363.
- **The reviewed mark not before release 2,** and together with L308: their first sync would make every mark outdated.
- L308 needs L189, L260 and L244. If it is merged without L288 or the other way round, see the first rows of batch twenty-five in #149.

<!-- conflicts:3 -->
**Tried:** 8 merges into `develop`, 5 with conflicts, in 20 files. After all waves so far: 7 with conflicts, in 103 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L304 | `ChangeDeserializationRegressionData.latest.verified.txt`, `DataModelSnapshotTests.VerifyChangeModels.verified.txt` (final state); `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (b16a3a071); `LcmCrdtDbContextModelSnapshot.cs` (60ef637c9) | 24 |
| L309 | `getting-started.md` (addfe82b5) | 20 |
| L333 | `ChangeDeserializationRegressionData.latest.verified.txt`, `SnapshotDeserializationRegressionData.latest.verified.txt`, `DataModelSnapshotTests.VerifyChangeModels.verified.txt`, `HistoryService.cs`, `LcmCrdtDbContextModelSnapshot.cs`, `ActivityItemChangePreview.svelte` and 1 more (final state); `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (b16a3a071) | 17 |
| L334 | `index.md`, `BrowseView.svelte` (d9281245d); `DictionaryEntry.svelte`, `EntryRow.svelte` (final state) | 7 |
| L341 | `EntryEditor.svelte` (99b1d6381) | 13 |
<!-- end -->

## L. The sync checks

L132, L141, L150, L151, L178, one after another.

- **Brings:** 18,000 lines of tests that compare our sync with real FieldWorks histories.
- **When:** they list known failures, and nearly every fix above removes some of them. Early, they guard all later merges, but each fix must then shorten the lists, and its own branch doesn't. Late, take the lists from #149 as they are. I suggest late, after release 1.
- **Read closely:** nothing for users. The lists of known failures say what still differs from FieldWorks.

<!-- conflicts:L -->
**Tried:** 5 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->
