# Waves

Inside a wave the order is free, except where "after" says so. L is the lexbox fork, H the Harmony fork. "Skim" means: the reviews of the agents and green tests are probably enough. The tables of conflicts come from `rehearse.py`: git only, nothing was built.

**About the conflicts.** Each table counts what git reports when only this wave is merged into the fork's `develop`. "All waves so far" is the count when every wave before it is in as well, and is an upper limit, because the script keeps both sides of a conflict instead of solving it. "Solved in" names merges below #149 that joined the branch and changed that file by hand. Where it says "final state", take the file from `claude/lab-batch25`. Translation files are not listed: keep both sides, then run `pnpm i18n:extract`.

**In numbers:** 198 lexbox merges. Wave by wave, 59 of them conflict, in 248 files; more than half of those files are in release 2. All one after another, 105 conflict.

**Harmony:** all 19 merge into its `main` with conflicts in 7 of them: H4, H16, H11, H12, H8, H17, H20. The copy in `backend/harmony` of #149 is these pull requests without H20 and H21, solved; take the files from there.

## A. Steady tests

L139, L237, L179, L264, L364.

- **Brings:** red runs that mean something. L139 stops two test files that fail at random in WebKit; 22 of the pull requests here are red only because of them. L179 cures a test that fails at random and is the reason why L190 is red.
- **Read closely:** nothing. L179 and L364 change a few lines of the app.
- **Skim:** the rest.

<!-- conflicts:A -->
**Tried:** 5 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->

## Release 1: groundwork (model version 3)

**Harmony first:** H13, H14, H15, then H4 and H16, in one Harmony release.
**Then, in this order:** L257 (holds L130 and L244), L299, L123, L269, L152, L159, L180, L267, L271, L275, L119, L282, L324, L164.

- **Brings:** every project is ready for new kinds of changes. A failed sync no longer undoes newer edits, and a FieldWorks file that can be read only in part no longer loses data. The sync dialog says what FieldWorks lacks.
- **Read closely:** L257, L180, L267, L324, H14, H16. **Stored:** two migrations of the app's database (L123, L269) and one full rebuild of each project.
- **Skim:** L299 (a test), L119, L152, L159, L271, L275, L282.
- **All or nothing:** L267 needs L123 and L180. L269 and L275 need L267. L324 and L164 belong together.
- **Deploy:** server, a few days, then the apps. `lab-notes/groundwork.md` on `claude/lab-groundwork-together` says what to watch and how to go back. That branch has all of it in one piece with every conflict solved: compare your result with it.
- **Before it goes out:** search the server's log for "Project contains a corrupted record". Each hit in the dictionary is a project that will stop until somebody repairs it.

<!-- conflicts:1 -->
**Tried:** 16 merges into `develop`, 6 with conflicts, in 16 files. After all waves so far: 6 with conflicts, in 16 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L123 | `SyncTests.cs` (76c8a04ef) | 1 |
| L267 | `MergeRoutes.cs`, `SyncHostedService.cs`, `CrdtFwdataProjectSyncService.cs` (1369b2aff); `FlexBridgeMetadataCacheTests.cs` (final state) | 4 |
| L271 | `MergeRoutes.cs` (814900190) | 1 |
| L275 | `AGENTS.md`, `FwHeadlessConfig.cs`, `MergeRoutes.cs`, `SyncHostedService.cs` (9b0961c73); `SyncWorkerTestHarness.cs` (final state) | 5 |
| L119 | `SyncTests.cs` (5ecc4ab3c) | 1 |
| L324 | `FwDataMiniLcmApi.cs`, `LcmUi.cs`, `fwheadless-merge.md` (67b709f22); `CrdtFwdataProjectSyncService.cs` (46b5feefc) | 4 |
<!-- end -->

## B. Screens and names

L134 and L135 first, then L183, L184, L306, L190, L194, L196, L204, L208, L218, L225, L247, L270, L274, L322, L326, L338, L346, L353, L361, L157, L174, L261, L323, L327, L343.

- **Brings:** names for screen readers, fields that follow the view, fonts from FieldWorks, a clearer home page, adding parts of speech, a tree for semantic domains, the app in the device's language, buttons for special letters.
- **Read closely:** L157 (writes list items to FieldWorks), L218 (loads the whole home page anew).
- **Skim:** the rest. A person should see the wording of L327 and L346.
- **After:** L261 after L174, L306 after L184.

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

<!-- conflicts:K -->
**Tried:** 4 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 1 with conflicts, in 1 files.
<!-- end -->

## Release 2: links, variants, merging, custom fields, reversal entries (model versions 4 to 6)

**Not before release 1 is in people's hands.** Server first.
**Harmony first:** H8, H17, H18, H19, H21, in one release.

| Version | Pull requests, in this order |
| --- | --- |
| 4 | L281, L283, L305, L284, L285, L288, L319, L342, L357, L293, L298, L362. Also L195 and L226, which need a new base |
| 5 | L202, L203, L222, L314, L303, L321, L325 |
| 6 | L219, L233, L310 |

- **Brings:** what FieldWorks users miss most in FW Lite.
- **Read closely:** nearly all of it, first the stored types: L281, L284, L288, L202, L314, L233. Then what writes to FieldWorks: L283, L222, L293. The list of every stored format is in `lab-notes/formats/README.md` on `claude/lab-batch25`.
- **Skim:** L305, L285, L319, L219, L310, L195, L226.
- **All of version 4 goes into one release,** also because a version can't change once it is out. L288 needs L243 and L111 from wave F. L298 needs L133 and L277 from wave D.
- **Each branch uses the next free number.** Git can leave two `Add(4, ...)` without a conflict: read that block in `LcmCrdtKernel.cs` after every merge.
- **Don't solve these conflicts again.** The three versions were built side by side and meet for the first time in #149. I would have an agent cut one branch per model version from #149, and use the pull requests for reading.

<!-- conflicts:2 -->
**Tried:** 24 merges into `develop`, 12 with conflicts, in 136 files. After all waves so far: 20 with conflicts, in 223 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L288 | `HistoryServiceChangeContextTests.cs` (d46bc389b); `change-summary.test.ts` (741d989c3) | 9 |
| L293 | `MergeSync.cs` (30f74964a); `CrdtEntryApi.cs` (cd9d54e90) | 6 |
| L298 | `HistoryServiceChangeContextTests.cs` (beb0dbb50); `change-summary.test.ts` (62312ef6f); `EntryOrSensePicker.svelte` (6147af013) | 26 |
| L202 | `AGENTS.md`, `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (999b6809d); `ReinforcedFwLiteTypingConfig.cs`, `ChangeDeserializationRegressionData.latest.verified.txt`, `TranslationChangeDeserializationTests.cs`, `UseChangesTests.cs`, `MigrationTests_FromScriptedDb.v1.ProjectSnapshot.verified.txt`, `MigrationTests_FromScriptedDb.v1.Snapshots.verified.txt` and 27 more (93b63d1e1); `QueryEntryTests.cs`, `CreateEntryChange.cs` (final state); `MiniLcmRepository.cs`, `CrdtEntryApi.cs` (3b8830ee3) | 43 |
| L203 | `FwDataMiniLcmApi.cs` (603c62f61) | 1 |
| L222 | `MergeRoutes.cs` (5fdb1d2cd); `SyncHostedService.cs` (344491814); `AGENTS.md` (999b6809d); `SyncFixture.cs` (97fe8b1cf); `sena-3-live.verified.sqlite` (final state); `sena-3-live_snapshot.verified.txt` (b5f799b5a); `CrdtFwdataProjectSyncService.cs`, `MigrationTests.cs`, `blank-project-template.json`, `ProjectImporter.cs`, `MiniLcmApiExtensions.cs`, `ProjectSnapshot.cs` (72cf9c672); `MigrationTests_FromScriptedDb.v1.ProjectSnapshot.verified.txt`, `MigrationTests_FromScriptedDb.v2.ProjectSnapshot.verified.txt` (93b63d1e1); `fwheadless-merge.md` (f7a2b78ad) | 13 |
| L314 | `ChangeDeserializationRegressionData.latest.verified.txt`, `SnapshotDeserializationRegressionData.legacy.verified.txt`, `LcmCrdtDbContextModelSnapshot.cs`, `fwheadless-merge.md` (18f9919c4) | 4 |
| L303 | `MiniLcmJsInvokable.cs`, `IMiniLcmJsInvokable.ts` (final state); `faq.md`, `in-memory-demo-api.ts`, `test.d.ts` (29456297d); `index.md`, `EntryEditor.svelte`, `event-bus.ts`, `demo-entry-data.ts` (1aead4411); `ExampleEditorPrimitive.svelte` (e599c8bba) | 19 |
| L321 | `EntrySearchService.cs`, `UpdateEntrySearchTableInterceptor.cs`, `LcmCrdtDbContextModelSnapshot.cs`, `BrowseView.svelte`, `EntryRow.svelte`, `in-memory-demo-api.ts` (5bd3b5080); `MasterDetailView.svelte` (final state); `EntryView.svelte` (8c6c10e09) | 9 |
| L325 | `SyncTests.cs`, `ReinforcedFwLiteTypingConfig.cs`, `MigrationTests.cs`, `HistoryService.cs`, `LcmCrdtDbContextModelSnapshot.cs`, `CrdtEntryApi.cs` and 3 more (29456297d); `MiniLcmRepository.cs`, `CrdtComplexFormComponentApi.cs` (74dfb5982); `HarmonyChangeWriter.cs`, `HomographResolver.cs`, `ActivityItemChangePreview.svelte`, `change-header.test.ts`, `change-header.ts`, `notifications.ts` (final state); `ShadcnProjectView.svelte`, `EntryMenu.svelte` (451491a21); `ActivityItem.svelte` (c8eeb68d3); `EntryView.svelte` (d8dfdaf27) | 7 |
| L233 | `AGENTS.md`, `SyncTests.cs`, `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (999b6809d); `sena-3-live_snapshot.verified.txt` (84e9dca59); `CrdtFwdataProjectSyncService.cs` (4ea776e9a); `ChangeDeserializationRegressionData.latest.verified.txt`, `UseChangesTests.cs`, `MigrationTests_FromScriptedDb.v1.ProjectSnapshot.verified.txt`, `MigrationTests_FromScriptedDb.v2.ProjectSnapshot.verified.txt`, `SnapshotDeserializationRegressionData.latest.verified.txt`, `LcmCrdtDbContextModelSnapshot.cs` and 6 more (302daa56e); `CrdtMiniLcmApi.cs`, `fwheadless-merge.md` (7dd84b2de) | 22 |
| L310 | `MiniLcmJsInvokable.cs`, `ReinforcedFwLiteTypingConfig.cs`, `MiniLcmRepository.cs`, `faq.md`, `index.md`, `IMiniLcmJsInvokable.ts` and 4 more (08c667349) | 11 |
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

## Last: built on top of #149

L316, then L349 and L355. L332 at the very end.

- **Brings:** a page for adding words by voice, photo or typing, and one standard for button labels.
- **Can't be merged as they are:** their branches hold all of #149. Take only their own difference to the base branch (see "How to merge one" in README.md; BASE is `claude/add-words-base`, `claude/lab-add-words-on-everything` or `claude/button-labels-base`).
- **Read closely:** L316.
- L332 changes labels everywhere, so tests of other branches that look for an old label fail afterwards.
