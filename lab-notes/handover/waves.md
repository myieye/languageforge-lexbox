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
**Tried:** 1 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->

## Release 2: links, variants, merging, custom fields, reversal entries (model versions 4 to 6)

Branch `claude/lab-release2-together`, on top of release 1. The page for the day is `lab-notes/release2/rollout.md` there, and `lab-notes/release2/contents.md` says what is in, what is out and why.

- **Not before release 1 is on the server.** Server first, then the apps.
- **Brings:** what FieldWorks users miss most in FW Lite. Merging is offered in FieldWorks projects only.
- **Read closely:** first the stored types, which can't change any more: L281, L284, L288, L202, L314, L233. Then what writes to FieldWorks: L283, L222, L293, L385, L391. Then what writes by itself: L407.
- **Skim:** L305, L285, L319, L219, L310, L388, L392.
- **Pull requests in it:** L133, L189, L111, L171, L243, L217, L281, L283, L305, L284, L285, L288, L319, L342, L357, L293, L298, L362, L202, L203, L222, L314, L303, L219, L233, L310, L389, L391, L388, L392, L417, L407, L385, L408, L369.

<!-- conflicts:2 -->
**Tried:** 1 merges into `develop`, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->

## A. Steady tests

L139, L237, L179, L264, L364.

- **Brings:** red runs that mean something. L139 stops two test files that fail at random in WebKit; 22 of the pull requests here are red only because of them. L179 cures a test that fails at random and is the reason why L190 is red.
- **Read closely:** nothing. L179 and L364 change a few lines of the app.
- **Skim:** the rest.
- **New since December 30:** L386, L402, L405: the demo project and test data.

<!-- conflicts:A -->
**Tried:** 8 merges into release 2, 0 with conflicts, in 0 files. After all waves so far: 0 with conflicts, in 0 files.
<!-- end -->

## B. Screens and names

L134 and L135 first, then L183, L184, L306, L190, L194, L196, L204, L208, L218, L225, L247, L270, L274, L322, L326, L338, L346, L353, L361, L157, L174, L261, L323, L327, L343.

- **Brings:** names for screen readers, fields that follow the view, fonts from FieldWorks, a clearer home page, adding parts of speech, a tree for semantic domains, the app in the device's language, buttons for special letters.
- **Read closely:** L157 (writes list items to FieldWorks), L218 (loads the whole home page anew).
- **Skim:** the rest. A person should see the wording of L327 and L346.
- **After:** L261 after L174, L306 after L184.
- **New since December 30:** L366, L377 (right to left), L367, L368, L381, L382, L384, L387, L393 to L396, L401, L404, L412, L413, L421, L424, L426, L428, L429, L432 to L434: small faults, screen readers, large text. L195 and L226 finish the variants of release 2. L376, the standard for button labels, comes at the very end of everything.

<!-- conflicts:B -->
**Tried:** 54 merges into release 2, 37 with conflicts, in 137 files. After all waves so far: 37 with conflicts, in 137 files. Only in translations: L183, L218, L381, L382.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L195 | `EntryOrSensePicker.svelte` (6147af013) | 1 |
| L226 | `CrdtEntryApi.cs` (7d05b4476) | 1 |
| L135 | `NewEntryDialog.svelte` (final state) | 1 |
| L184 | `DictionaryEntry.svelte`, `EntryRow.svelte`, `writing-system-service.svelte.ts` (8b1f49275) | 3 |
| L306 | `writing-system-service.svelte.ts` (3fdeb17a7) | 1 |
| L190 | `public.yaml` (16364f998) | 1 |
| L196 | `DictionaryEntry.svelte`, `Headwords.svelte`, `multi-ws-input.svelte`, `ws-input.svelte`, `EntryRow.svelte`, `SenseRow.svelte` and 1 more (cd75f9077) | 7 |
| L208 | `ShadcnProjectView.svelte`, `in-memory-demo-api.ts` (22cb606a6) | 2 |
| L225 | `IFwEvent.cs`, `CombinedProjectsService.cs`, `FwEventType.ts`, `index.ts`, `EntryOrSensePicker.svelte`, `event-bus.ts` (83cc48d36) | 6 |
| L274 | `multi-select.svelte` (896405372) | 1 |
| L338 | `ComplexFormComponentTests.cs`, `LcmHelpers.cs`, `LcmCrdtKernel.cs`, `ComplexFormComponentTestsBase.cs` (6a6326378) | 4 |
| L346 | `PreferenceKey.cs`, `getting-started.md`, `HomeView.svelte`, `PreferenceKey.ts`, `view-service.svelte.test.ts`, `view-service.svelte.ts` (c03e67b52) | 6 |
| L353 | `DotnetProjectView.test.ts` (fcede5134) | 1 |
| L361 | `EntryEditorPrimitive.svelte` (ffebf3b22) | 1 |
| L157 | `SyncTests.cs`, `SenseEditorPrimitive.svelte`, `event-bus.ts` (4e670bce3); `IFwEvent.cs`, `ProjectEventBus.cs`, `MiniLcmApiNotifyWrapperTests.cs`, `SenseSync.cs`, `index.md`, `FwEventType.ts` and 1 more (final state) | 10 |
| L174 | `index.md`, `select.svelte` (de35aab6c); `SenseEditorPrimitive.svelte` (a3346a93d); `SemanticDomainSelect.svelte` (final state) | 4 |
| L261 | `semantic-domains.ts` (2a79357b2) | 1 |
| L323 | `index.ts` (ade11f81a) | 1 |
| L327 | `App.svelte` (final state); `HomeView.svelte`, `ProjectSidebar.svelte` (7bbe2da12) | 3 |
| L343 | `ReinforcedFwLiteTypingConfig.cs`, `MiniLcmRepository.cs`, `index.ts`, `EditEntryDialog.svelte`, `NewEntryDialog.svelte`, `project-storage.svelte.ts` and 2 more (7738e14aa); `EntryOrSensePicker.svelte` (4b78eba9e) | 9 |
| L366 | `faq.md`, `multi-select.svelte`, `multi-ws-input.svelte`, `select.svelte`, `ws-input.svelte`, `reorderer-item-list.svelte` and 1 more (cf47c9be9); `DictionaryEntry.svelte`, `Headwords.svelte`, `PictureViewerDialog.svelte`, `SenseRow.svelte` (df653b6e8); `EntryOrSensePicker.svelte`, `DiffMultiString.svelte`, `writing-system-service.svelte.ts` (final state); `PictureImage.svelte`, `EntryRow.svelte`, `EntryView.svelte`, `ReviewList.svelte` (038d3ccfa) | 18 |
| L377 | `stomp-safe-input.svelte` (c35028138) | 1 |
| L367 | `EntryRow.svelte`, `SenseRow.svelte` (57432c1cb) | 2 |
| L368 | `SubjectPopup.svelte` (c36bced6b) | 1 |
| L384 | `MissingSelect.svelte` (8d2769fb2); `DashboardView.svelte`, `dashboard-task-stats.test.ts` (9df2cad55) | 3 |
| L387 | `NewEntryDialog.svelte`, `EntryEditorPrimitive.svelte` (54ad5a7a0) | 2 |
| L394 | `index.md`, `HomeView.svelte` (40c659ddf) | 2 |
| L395 | `EntryView.svelte` (6e285c0a9) | 1 |
| L396 | `faq.md`, `CommentItem.svelte` (9b2968e89); `Server.svelte` (final state); `badge-list.svelte`, `CommentPanel.svelte` (eea824c87); `EntryView.svelte` (85b05bfba) | 6 |
| L401 | `tasks.test.ts` (516e0e86b) | 1 |
| L412 | `HomeView.svelte`, `OpenFromFolderItem.svelte`, `ProjectListItem.svelte`, `Server.svelte`, `home.page.ts` (final state); `DictionaryEntry.svelte`, `Headwords.svelte`, `CommentThread.svelte`, `AddObjectDialog.svelte`, `ReviewList.svelte` (f58f7f4ef); `multi-ws-input.svelte`, `rich-multi-ws-input.svelte`, `responsive-menu-trigger.svelte`, `EntryEditor.svelte` (d3a1e94b3); `EntryOrSensePicker.svelte` (f92834d1a); `NotificationOutlet.svelte` (015b21ec0); `SubjectPopup.svelte` (8da550abb) | 17 |
| L413 | `ActivityView.svelte`, `change-summary.ts` (86e01592b) | 2 |
| L421 | `service-provider-dotnet.ts` (da2b9d00a) | 1 |
| L432 | `NotificationOutlet.svelte` (final state) | 1 |
| L433 | `ProjectSidebar.svelte` (final state) | 1 |
| L434 | `change-header.ts` (final state) | 1 |
| L376 | `HomeView.svelte`, `OpenFromFolderItem.svelte`, `Server.svelte`, `EditEntryDialog.svelte`, `ComplexFormComponents.svelte`, `ComplexForms.svelte` and 7 more (final state) | 13 |
<!-- end -->

## C. Search and the word list

In this order: L124, L125, L126, L127, L192, L162, L191, L301, L352. Any time: L239, L198, then L232, L201.

- **Brings:** search in definitions and examples, a list that says what a filter hides, jumping to a letter, sorting by gloss, a fast filter for parts of speech, a readable history.
- **Read closely:** L125 and L192. **Stored:** L125 makes the search index of every project again.
- **Skim:** L239, L201, L232, L126.
- **New since December 30:** L321, L325, L397, L398 (custom fields, notes and more in search and filters; L321 makes the search table again), L418, L422.

<!-- conflicts:C -->
**Tried:** 19 merges into release 2, 15 with conflicts, in 92 files. After all waves so far: 17 with conflicts, in 126 files. Only in translations: L126, L191.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L124 | `in-memory-demo-api.ts` (2f1f6c33d) | 1 |
| L125 | `SearchIndexUpgradeTests.cs`, `UpdateEntrySearchTableInterceptor.cs`, `LcmCrdtDbContextModelSnapshot.cs` (final state); `EntrySearchService.cs` (e9434289a) | 4 |
| L127 | `project-storage.svelte.ts` (final state); `EntryRow.svelte` (1ed8aea1f); `in-memory-demo-api.ts` (8d60557da) | 5 |
| L192 | `SearchIndexStaysCurrentTests.cs`, `LcmCrdtDbContextModelSnapshot.cs` (final state); `EntrySearchService.cs` (e9434289a); `UpdateEntrySearchTableInterceptor.cs` (60ec20d49) | 4 |
| L162 | `public.yaml`, `in-memory-demo-api.ts` (addfe82b5); `MasterDetailView.svelte`, `SearchFilter.svelte` (final state); `BrowseView.svelte`, `EntryView.svelte` (8c6c10e09) | 10 |
| L301 | `EntryQueryHelpers.cs`, `Sorting.cs` (592f5804b); `MiniLcmRepository.cs` (addfe82b5); `EntryView.svelte` (8c6c10e09); `SortMenu.svelte` (final state) | 12 |
| L352 | `BrowseView.svelte` (89cb75665); `EntriesList.svelte` (b3aa9eeae); `EntryView.svelte` (cc4c6b2c7) | 4 |
| L239 | `EntryFilterMapProvider.cs`, `EntryFilter.cs` (eaebb0e0e) | 2 |
| L198 | `HistoryService.cs`, `index.md`, `change-header.ts`, `change-summary.ts`, `since-then.ts`, `utils.ts` and 3 more (6977898bb); `ActivityItemChangePreview.svelte`, `ActivityView.svelte`, `in-memory-demo-api.ts`, `test.d.ts` (103ab04b7) | 15 |
| L232 | `activity.test.ts` (final state) | 1 |
| L201 | `MiniLcmApiNotifyWrapper.cs`, `SyncResultsProcessor.cs`, `ActivityChangeInfoResolver.cs`, `HistoryService.cs` (bf6f49095) | 4 |
| L321 | `FwDataMiniLcmApi.CustomFields.cs`, `Json.cs`, `LcmCrdtDbContextModelSnapshot.cs`, `public.yaml`, `EntryRow.svelte`, `SearchFilter.svelte` and 2 more (5bd3b5080); `FwDataMiniLcmApi.cs` (8833a806d); `SearchIndexUpgradeTests.cs` (final state); `EntrySearchService.cs` (94abe48a2) | 12 |
| L325 | `SyncTests.cs`, `ReinforcedFwLiteTypingConfig.cs`, `MigrationTests.cs`, `HistoryService.cs`, `CrdtEntryApi.cs`, `ChangeSummary.svelte` and 3 more (29456297d); `LocalSyncService.cs`, `CommitHelpers.cs` (d04554791); `SyncResultsProcessor.cs` (b07d75762); `CrdtMiniLcmApi.cs` (97fe8b1cf); `MiniLcmRepository.cs`, `CrdtComplexFormComponentApi.cs`, `CrdtSenseApi.cs` (74dfb5982); `HarmonyChangeWriter.cs`, `HomographResolver.cs`, `ActivityItemChangePreview.svelte`, `change-header.test.ts`, `change-header.ts`, `notifications.ts` (final state); `LcmCrdtDbContextModelSnapshot.cs` (debfa7cd9); `ShadcnProjectView.svelte`, `EntryMenu.svelte` (451491a21); `ActivityItem.svelte` (c8eeb68d3); `HistoryView.svelte` (dd2d1a73d); `EntryView.svelte` (d8dfdaf27) | 30 |
| L397 | `public.yaml`, `in-memory-demo-api.ts` (5bd3b5080); `SearchFilter.svelte` (a0e90dc86) | 8 |
| L398 | `FwDataMiniLcmApi.cs` (1912f0d5d); `EntrySearchService.cs` (c7b51121a); `LcmCrdtDbContextModelSnapshot.cs` (0185db0ea); `getting-started.md` (82b686bf1) | 4 |
<!-- end -->

## D. Typing and saving

**Harmony first:** H20, best with H3 from wave E. Then L133, L277, L167, L185, L186, L354 in this order; L148 before L345; L356, L351, L347, L350, L358, L359, L278, L279, L221, L176 any time.

- **Brings:** nothing typed gets lost: when leaving a page, closing the app, or when somebody else edits the same word. Undo keeps working in formatted text.
- **Read closely:** L133, L277, L356, L148, H20.
- **Skim:** L221, L278, L279, L347, L350, L359.
- L351, L356 and L358 were still changing on December 30.
- **New since December 30:** L390, L400, L427 after L167; L399, L419, L435. L133 is in release 2. **Read closely:** L399 and L427. L371 in wave F needs a decision.

<!-- conflicts:D -->
**Tried:** 23 merges into release 2, 12 with conflicts, in 54 files. After all waves so far: 16 with conflicts, in 85 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L148 | `lcm-rich-text-editor.svelte` (136c4cfef) | 1 |
| L167 | `FwDataMiniLcmApi.cs` (e72fafb61); `MiniLcmApiNotifyWrapper.cs`, `CrdtMiniLcmApi.cs`, `IMiniLcmWriteApi.cs`, `MiniLcmApiValidationWrapper.cs`, `IMiniLcmJsInvokable.ts` (00e787879); `CurrentProjectService.cs`, `MiniLcmApiValidationWrapperTests.cs`, `EditEntryDialog.svelte`, `entry-persistence.svelte.ts` (final state); `CrdtEntryApi.cs` (99b5e6bc7); `DictionaryEntry.svelte` (a8080c0c6); `NewEntryDialog.svelte` (5d0e280c7); `autosave.svelte.ts` (b846fe7cd); `entry-autosave.svelte.ts` (e48064090); `merge-edit.test.ts` (8b94d03a1); `merge-edit.ts`, `in-memory-demo-api.ts` (9e93393c7); `EntryEditor.svelte` (95507ddbc); `EntryView.svelte` (546d4156d) | 27 |
| L185 | `autosave.svelte.ts` (5787f9477); `entry-autosave.svelte.ts` (e48064090); `notifications.ts` (51f837e23); `test.d.ts` (82954515a) | 5 |
| L186 | `fork-fwlite.yaml` (final state); `MiniLcmJsInvokable.cs` (3eef32674); `SyncResultsProcessor.cs`, `index.md`, `event-bus.ts`, `BrowseView.svelte` (af3631f74); `notifications.ts` (51f837e23); `in-memory-demo-api.ts` (9e93393c7) | 10 |
| L354 | `EntryQueryHelpers.cs` (382aa0354); `EntryEditor.svelte`, `EntryView.svelte` (b6dceef50) | 7 |
| L176 | `SyncFixture.cs` (final state); `lcm-rich-text-editor.svelte` (63c70c19d) | 2 |
| L347 | `EntryEditor.svelte` (e86bed591) | 4 |
| L351 | `NewEntryDialog.svelte`, `new-entry-morph-type.svelte.ts` (57ac7cb4a); `EntryEditor.svelte`, `BrowseView.svelte`, `EntriesList.svelte` (35f1a3c4e); `EntryView.svelte` (96d8c5da9); `focus-after-delete.test.ts` (final state) | 11 |
| L356 | `MiniLcmApiNotifyWrapper.cs` (aa26688cd); `CrdtEntryApi.cs` (7a28cd50f) | 2 |
| L390 | `NewEntryDialog.svelte` (5d0e280c7); `BrowseView.svelte`, `EntriesList.svelte`, `EntryView.svelte` (cd9077470) | 4 |
| L427 | `in-memory-demo-api.ts` (9e93393c7) | 3 |
| L435 | `LcmUi.cs` (final state) | 1 |
<!-- end -->

## E. Sending and receiving

**Harmony first:** H2, H3, H7, H9 (one stack), H6, H10, H11, H12. H3 must not go out without H2. H10 and H12 add the same tests: keep one set.
**Then:** L188 (with the new package only an update and three tests), L156, L107, L166, L348; L266, L344; L181 (holds L187); L320 with the fix from problems.md; L122, L160, L170, L199, L172, L173, L175, L236, L300.

- **Brings:** edits that never reached another device now do. The app says whether your work was sent, and why not.
- **Read closely:** H2, H3, L156, L181. **Server migration:** L266 adds an index on the table of commits. L344 lets servers start together when several migrations wait; have it in the same release.
- **Skim:** L160, L172, L173, L175, H6, H11, H12.
- **New since December 30:** L425, L430 (speed), H22. H2, H9 and L160 are in release 1.

<!-- conflicts:E -->
**Tried:** 20 merges into release 2, 12 with conflicts, in 24 files. After all waves so far: 14 with conflicts, in 38 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L188 | `HarmonyMixedVersionTests.cs` (final state) | 1 |
| L156 | `SyncService.cs`, `event-bus.ts`, `ProjectSidebar.svelte` (final state); `sync-dialog.test.ts` (c697f72e3); `test.d.ts` (3f30e4dc9) | 12 |
| L348 | `sync-dialog.test.ts` (19fecb37b) | 2 |
| L122 | `CombinedProjectsService.cs` (final state) | 1 |
| L199 | `SyncResultsProcessor.cs`, `SyncService.cs` (e56e2c7be) | 4 |
| L172 | `LcmMediaService.cs` (fd92ea6ab) | 1 |
| L173 | `how-sync-works.mdx`, `sync-dialog.test.ts`, `SyncDialogHost.svelte` (d2127613d) | 3 |
| L300 | `Program.cs` (3138eb537) | 1 |
| L187 | `CurrentProjectServiceTests.cs`, `LcmCrdtKernel.cs` (e242b43d5); `CrdtProjectsService.cs` (final state) | 3 |
| L181 | `BackgroundSyncService.cs` (6fbeabfeb); `CurrentProjectServiceTests.cs`, `CrdtProjectsService.cs`, `LcmCrdtKernel.cs` (final state) | 4 |
| L425 | `LocalSyncService.cs` (final state) | 2 |
| L430 | `MiniLcmRepository.cs` (final state) | 1 |
<!-- end -->

## F. Meanings keep their grammar in FieldWorks

L118, L138, L189, then L111, L117, L171, L243, L287, L292 (a stack). Any time: L147, L245, L131, L153. L260 after L138.

- **Brings:** moving, deleting or changing a meaning in FW Lite no longer damages its neighbours, subsenses or texts in FieldWorks. One endless sync is gone (L138).
- **Read closely:** L111, L171, L243, L189, L131. They write data that FW Lite users can't see.
- **Skim:** L117, L245, L153, L292.
- L171 and L243 go together.
- **New since December 30:** L370, L383, L371. L371 makes an exception to "a delete wins": decide that first. L111, L118, L138, L171, L189 and L243 are in the releases.

<!-- conflicts:F -->
**Tried:** 11 merges into release 2, 8 with conflicts, in 13 files. After all waves so far: 8 with conflicts, in 16 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L117 | `SyncTests.cs` (c156cc674); `SenseSync.cs` (final state) | 0 |
| L287 | `MorphoSyntaxExtensions.cs` (584afe219) | 1 |
| L292 | `MorphoSyntaxExtensions.cs` (584afe219) | 1 |
| L260 | `CrdtComplexFormComponentApi.cs` (47550bda2) | 5 |
| L131 | `SyncContextTests.cs` (final state); `SyncContext.cs` (8e901e1c7) | 2 |
| L153 | `DuplicateSenseMergeTests.cs`, `FlexBridgeMetadataCacheTests.cs` (final state) | 2 |
| L383 | `CrdtPictureApi.cs`, `OrderPicker.cs` (fbdd3d549) | 2 |
| L371 | `CrdtFwdataProjectSyncService.cs`, `fwheadless-merge.md` (final state) | 2 |
<!-- end -->

## G. FieldWorks projects as FieldWorks makes them

L155, L158, L165 then L289, L193 then L290, L291, L294 then L337, L200 then L297, L235, L238, L263, L217, L296.

- **Brings:** new words, affixes and complex forms look like those made in FieldWorks. Syncs stop failing on names, writing systems and pictures that one side knows differently.
- **Read closely:** L193, L200, L238, L165. **Stored:** L217 stores less on each meaning. That is easy now and hard to change after a release.
- **Skim:** L155, L291, L294, L337, L235, L263.
- **New since December 30:** L409, L420. L158 and L217 are in the releases.

<!-- conflicts:G -->
**Tried:** 16 merges into release 2, 13 with conflicts, in 28 files. After all waves so far: 13 with conflicts, in 36 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L165 | `FwDataMiniLcmApi.cs` (0bd0be354) | 1 |
| L289 | `FwDataMiniLcmApi.cs` (bd13d620f) | 1 |
| L193 | `MorphType.cs` (final state); `MiniLcmApiValidationWrapper.cs` (4e2ccda03); `getting-started.md` (3b0608f31) | 6 |
| L290 | `MiniLcmValidators.cs` (272fc564c); `MiniLcmApiUserFacingWrappers.cs` (final state) | 2 |
| L291 | `UpdateEntryTests.cs` (04629aec2); `SyncTests.cs` (0a20d7cd6) | 2 |
| L337 | `SyncTests.cs` (f83140248) | 2 |
| L200 | `SyncHostedService.cs`, `SyncWorkerTests.cs` (b2bcf8004); `SyncFixture.cs`, `SyncWorkerTestHarness.cs` (ffed68fd8); `CrdtFwdataProjectSyncService.cs` (bb7ff18bb); `fwheadless-merge.md` (939152cab) | 6 |
| L297 | `fwheadless-merge.md` (c599a77b8) | 1 |
| L235 | `MiniLcmRepository.cs` (ff3fb7713) | 2 |
| L238 | `FwDataMiniLcmApi.cs` (4f0825794) | 1 |
| L296 | `FwDataMiniLcmApi.cs`, `CreateEntryOptions.cs`, `EntrySync.cs`, `MiniLcmRouteDocs.cs`, `public.yaml` (139b660cb); `EntryView.svelte` (final state) | 9 |
| L409 | `FwDataMiniLcmApi.cs` (ca316e051) | 1 |
| L420 | `SyncHostedService.cs`, `SyncWorkerTests.cs` (bef7b1e04) | 2 |
<!-- end -->

## H. Restoring words, and a sync that survives trouble

**After release 1 is merged.** L143, then L144, then L231 and L302. L258, L242, L223, L214 with L207. L259, then L272.

- **Brings:** a deleted word can be restored, and one change can be undone, from the history. The server keeps what FieldWorks users sent when it is stopped in the middle.
- **Read closely:** L143, L214, L258, L272. **Stored:** L259 adds a note to commits; it can't change later, and the server goes first.
- **Skim:** L231, L207, L144.
- The warning of L207 still says that newer words are deleted. With L214 the sync is refused instead, so it needs new words.
- **New since December 30:** L380, L406. L258 is in release 1.

<!-- conflicts:H -->
**Tried:** 12 merges into release 2, 9 with conflicts, in 50 files. After all waves so far: 11 with conflicts, in 39 files. Only in translations: L302, L380.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L143 | `LocalSyncService.cs`, `SyncResultsProcessor.cs`, `CrdtMiniLcmApi.cs`, `MiniLcmRepository.cs`, `HarmonyChangeWriter.cs`, `HistoryService.cs` and 6 more (final state) | 2 |
| L144 | `ShadcnProjectView.svelte`, `EntryMenu.svelte` (451491a21); `ActivityItem.svelte`, `ActivityItemChangePreview.svelte`, `ChangeSummary.svelte`, `change-header.test.ts`, `change-header.ts`, `change-summary.ts` (final state); `NotificationOutlet.svelte`, `notifications.ts` (b9cf1372a); `EntryView.svelte` (d8dfdaf27); `in-memory-demo-api.ts` (41ab18e2c) | 2 |
| L223 | `AGENTS.md`, `SendReceiveHelpers.cs` (344491814) | 2 |
| L214 | `ProjectDeletionService.cs`, `ProjectDeletionServiceTests.cs` (final state); `SyncHostedService.cs`, `FakeHgHub.cs`, `SyncSimulation.cs`, `fwheadless-merge.md` (344491814) | 5 |
| L207 | `fwheadless-merge.md` (49af3c24f) | 1 |
| L242 | `SyncSimulation.cs` (04242d56c) | 1 |
| L259 | `MiniLcmRepository.cs`, `HarmonyChangeWriter.cs` (09eaa0406) | 3 |
| L272 | `PendingMergeService.cs`, `SyncHostedService.cs`, `CrdtFwdataProjectSyncService.cs`, `ProjectSnapshotService.cs`, `CrdtMiniLcmApi.cs`, `ProjectSnapshot.cs` and 2 more (c7bc89eed); `fwheadless-merge.md` (6761d1345) | 10 |
| L406 | `CommitHelpers.cs` (cfa88139e); `ChangeSummary.svelte` (225030f9c); `entry-persistence.svelte.ts`, `EntryEditor.svelte` (final state); `EntryView.svelte` (880640cca) | 10 |
<!-- end -->

## I. Sound and pictures

L240, L248, L262, L265, then L276. L251 after L183 (wave B), then L254. L197 after L200 (wave G).

- **Brings:** turning on audio in the app, recordings inside the field they belong to, sharing media over Wi-Fi.
- **Read closely:** L197 and L254 (both write to FieldWorks), L276.
- **Skim:** L240, L248.
- **New since December 30:** L403, L414, L415, L423. **Read closely:** L415 decides which files the server deletes.

<!-- conflicts:I -->
**Tried:** 12 merges into release 2, 7 with conflicts, in 37 files. After all waves so far: 7 with conflicts, in 44 files. Only in translations: L240, L414.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L197 | `SyncHostedService.cs`, `SyncWorkerTests.cs` (b2bcf8004); `FwDataMiniLcmApi.cs`, `CrdtFwdataProjectSyncService.cs` (bb7ff18bb); `SyncFixture.cs`, `SyncWorkerTestHarness.cs` (ffed68fd8); `IFwEvent.cs`, `SyncResultsProcessor.cs`, `index.md`, `FwEventType.ts`, `EntryEditorPrimitive.svelte`, `dialogs-service.ts` and 1 more (1f83d6ae9); `MiniLcmJsInvokable.cs`, `in-memory-demo-api.ts` (2905cbe8e); `fwheadless-merge.md` (939152cab); `ViewPicker.svelte` (final state) | 15 |
| L251 | `DialogsProvider.svelte`, `dialogs-service.ts` (1d2f76713); `AudioDialog.svelte` (700992307); `notifications.ts` (final state) | 10 |
| L254 | `record-audio.md` (final state); `DialogsProvider.svelte`, `dialogs-service.ts` (1d2f76713); `EntryEditorPrimitive.svelte` (d34d17b8e); `notifications.ts`, `project-storage.svelte.ts` (f78adbeb6) | 8 |
| L265 | `ReferencedMedia.cs` (final state); `LcmMediaService.cs` (130a47572) | 2 |
| L276 | `LcmMediaService.cs` (8be2f1763) | 2 |
| L415 | `MediaFileService.cs`, `LcmMediaService.cs` (a48c34b82); `SyncHostedService.cs`, `SyncWorkerTestHarness.cs` (e52e513a4); `MediaFile.cs` (final state) | 5 |
| L423 | `MediaDownloadTests.cs`, `LcmMediaService.cs` (final state) | 2 |
<!-- end -->

## J. Other ways in: web API, Paratext, plugins, new projects, allomorphs

L181 (wave E), then L227, L228, L230, L229. L220, L336, L331 any time. L328, L329, L360 in this order.

- **Brings:** the Paratext extension picks the right dictionary and gets readable errors. Allomorphs can be seen and added. A dictionary can start without FieldWorks (beta).
- **Read closely:** L227 (a mistake writes to the wrong dictionary, and no test covers the extension), L329 (writes to FieldWorks), L336.
- **Skim:** L229, L230, L328.
- L228 refuses requests that were accepted before.
- **New since December 30:** L410, L416.

<!-- conflicts:J -->
**Tried:** 12 merges into release 2, 8 with conflicts, in 30 files. After all waves so far: 7 with conflicts, in 42 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L227 | `BackgroundSyncService.cs` (6fbeabfeb); `CurrentProjectServiceTests.cs`, `CrdtProjectsService.cs`, `LcmCrdtKernel.cs` (final state) | 0 |
| L228 | `MiniLcmRouteDocs.cs`, `public.yaml` (640586cbd) | 4 |
| L220 | `integrations.md` (1e6d4e079); `lexicon-picker.tsx`, `select-lexicon.web-view.tsx` (final state); `main.ts` (f6ca0fbe6) | 4 |
| L336 | `plugin-api-adapter.ts` (final state) | 1 |
| L328 | `MiniLcmJsInvokable.cs`, `ReinforcedFwLiteTypingConfig.cs`, `IMiniLcmReadApi.cs`, `index.md`, `IMiniLcmFeatures.ts`, `IMiniLcmJsInvokable.ts` and 2 more (final state); `EntryEditorPrimitive.svelte` (3a58afdc4) | 9 |
| L329 | `MiniLcmApiNotifyWrapper.cs`, `MiniLcmJsInvokable.cs`, `MiniLcmApiNotifyWrapperTests.cs`, `index.md`, `in-memory-demo-api.ts` (578e96f45) | 7 |
| L331 | `CombinedProjectsService.cs`, `ReinforcedFwLiteTypingConfig.cs`, `index.md`, `in-memory-demo-api.ts` (77aeb09f8) | 15 |
| L416 | `DuplicateCheck.svelte` (b520ebc39) | 2 |
<!-- end -->

## K. Accounts and links to join a project (lexbox.org only)

L311, L312, L315, L317, one after another.

- **Brings:** people come back to the page they started on after registering. L315 and L317 are switched off.
- **Read closely:** L315 and L317 in full. **Server migration:** L315 adds three tables. L344 has to be in the same release.
- **Skim:** L311, L312.
- **New since December 30:** L372, L378.

<!-- conflicts:K -->
**Tried:** 6 merges into release 2, 1 with conflicts, in 4 files. After all waves so far: 2 with conflicts, in 14 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L372 | `IFwEvent.cs`, `CombinedProjectsService.cs`, `FwEventType.ts`, `index.ts` (c54e8feb4) | 13 |
<!-- end -->

## M. The page for adding words

L365, then L373, L374, L375, L379.

- **Brings:** a page for adding words by voice, photo or typing, and going through a word list. With search and restoring, it is what people will see most.
- **Needs:** L193, L174 and L254 with what is below it. The base branch `claude/add-words-needs` has exactly these.
- **Read closely:** L365. It must never lose a word.
- These replace L316, L349 and L355, which contain all of #149. Cures that were made on #149 later (batches thirty-six to forty) may be missing here: compare the folder with #149.

<!-- conflicts:M -->
**Tried:** 5 merges into release 2, 3 with conflicts, in 48 files. After all waves so far: 4 with conflicts, in 32 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L365 | `SyncHostedService.cs`, `SyncWorkerTests.cs` (b2bcf8004); `FwDataMiniLcmApi.cs`, `MiniLcmJsInvokable.cs`, `MiniLcmApiValidationWrapper.cs`, `IMiniLcmJsInvokable.ts` (e72fafb61); `SyncFixture.cs`, `SyncWorkerTestHarness.cs` (ffed68fd8); `CrdtFwdataProjectSyncService.cs` (3b0608f31); `IFwEvent.cs`, `SyncResultsProcessor.cs`, `FwEventType.ts`, `event-bus.ts` (1f83d6ae9); `MiniLcmApiNotifyWrapper.cs`, `MiniLcmApiValidationWrapperTests.cs`, `MorphType.cs`, `ProjectSidebar.svelte`, `ViewPicker.svelte`, `SemanticDomainSelect.svelte` and 1 more (final state); `CrdtMiniLcmApi.cs`, `CrdtEntryApi.cs`, `IMiniLcmWriteApi.cs` (99b5e6bc7); `getting-started.md`, `EntryEditorPrimitive.svelte` (d34d17b8e); `index.md` (de35aab6c); `fwheadless-merge.md` (939152cab); `autosave.svelte.ts`, `merge-edit.ts`, `in-memory-demo-api.ts` (9e93393c7); `entry-autosave.svelte.ts` (5121cf331); `merge-edit.test.ts` (8b94d03a1); `SenseEditorPrimitive.svelte` (a3346a93d); `notifications.ts` (95507ddbc); `dialogs-service.ts` (1d2f76713); `project-storage.svelte.ts` (f78adbeb6) | 10 |
| L374 | `in-memory-demo-api.ts` (49bdf078c) | 4 |
| L375 | `MiniLcmJsInvokable.cs`, `ReinforcedFwLiteTypingConfig.cs`, `CrdtMiniLcmApi.cs`, `CrdtEntryApi.cs`, `IMiniLcmJsInvokable.ts` (a970657ea); `BasicApiTestsBase.cs`, `IMiniLcmReadApi.cs` (final state); `event-bus.ts`, `writing-system-service.svelte.ts` (1f83d6ae9); `project-storage.svelte.ts` (f78adbeb6); `in-memory-demo-api.ts` (49bdf078c) | 14 |
<!-- end -->

## Release 3: reviewed mark, subsenses, default views (model versions 7 to 10)

L304, L309, L363 (7), L308 (8), L333, L334 (9), L340, L341 (10). Server first.

- **Brings:** checking other people's work, numbers of subsenses as in FieldWorks, one view for the whole team.
- **Read closely:** L304, L308, L333, L340: all four are stored for good.
- **Skim:** L309, L334, L341, L363.
- **The reviewed mark not before release 2,** and together with L308: their first sync would make every mark outdated.
- L308 needs L189, L260 and L244. If it is merged without L288 or the other way round, see the first rows of batch twenty-five in #149.

<!-- conflicts:3 -->
**Tried:** 8 merges into release 2, 7 with conflicts, in 86 files. After all waves so far: 7 with conflicts, in 119 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L308 | `FwDataMiniLcmApi.cs` (950ab72d3); `sena-3-live.verified.sqlite`, `ChangeDeserializationRegressionData.latest.verified.txt`, `DataModelSnapshotTests.VerifyChangeModels.verified.txt`, `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `ChangeType.ts` (56de90895); `CrdtFwdataProjectSyncService.cs`, `DiffCollection.cs`, `SyncContext.cs`, `fwheadless-merge.md` (27d3425ff); `CrdtMiniLcmApi.cs`, `LcmCrdtKernel.cs`, `LcmCrdtDbContextModelSnapshot.cs`, `MiniLcmApiValidationWrapper.cs`, `ChangeSummary.svelte`, `DictionaryEntry.svelte` and 2 more (94adb5079); `EntryEditor.svelte` (ad84630b3) | 25 |
| L304 | `MiniLcmJsInvokable.cs`, `SyncResultsProcessor.cs`, `ChangeDeserializationRegressionData.latest.verified.txt`, `UseChangesTests.cs`, `SnapshotDeserializationRegressionData.latest.verified.txt`, `DataModelSnapshotTests.VerifyChangeModels.verified.txt` and 5 more (final state); `DataModelSnapshotTests.VerifyDbModel.verified.txt`, `LcmCrdtDbContextModelSnapshot.cs` (60ef637c9); `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (b16a3a071); `CrdtMiniLcmApi.cs` (1369b2aff); `change-summary.ts` (ab9e41e4b) | 25 |
| L309 | `SearchIndexUpgradeTests.cs`, `EntrySearchService.cs`, `MasterDetailView.svelte`, `project-storage.svelte.ts` (final state); `ActivityChangeInfoResolver.cs` (15b464334); `UpdateEntrySearchTableInterceptor.cs` (60ef637c9); `public.yaml`, `getting-started.md` (addfe82b5); `index.md`, `EntryRow.svelte`, `SearchFilter.svelte`, `in-memory-demo-api.ts`, `test.d.ts` (cdf220ffb); `ActivityItemChangePreview.svelte`, `change-header.ts` (83d5fd6ac); `since-then.ts` (44681f91f); `BrowseView.svelte` (c4d5ec2bd); `EntryView.svelte` (efd270c15) | 22 |
| L333 | `ChangeDeserializationRegressionData.latest.verified.txt`, `SnapshotDeserializationRegressionData.latest.verified.txt`, `DataModelSnapshotTests.VerifyChangeModels.verified.txt`, `DataModelSnapshotTests.VerifyDbModel.verified.txt`, `DataModelSnapshotTests.VerifyIObjectWithIdModels.verified.txt`, `ActivityChangeInfoResolver.cs` and 7 more (final state); `DataModelSnapshotTests.VerifyModelVersions.verified.txt`, `LcmCrdtKernel.cs` (b16a3a071); `ChangeSummary.svelte` (a6c6c01ce) | 17 |
| L334 | `getting-started.md`, `index.md`, `ChangeSummary.svelte`, `BrowseView.svelte` (d9281245d); `ShadcnProjectView.svelte`, `ViewPicker.svelte` (03c9b7874); `view-service.svelte.ts` (1768621e9) | 11 |
| L340 | `change-summary.ts`, `DiffFieldRows.svelte` (d9281245d); `entity-diffs.stories.svelte` (final state) | 3 |
| L341 | `stomp-safe-input.svelte`, `stomp-safe-lcm-rich-text-editor.svelte`, `EntryEditor.svelte` (99b1d6381); `ItemList.svelte`, `OverrideFields.svelte` (cf2204fac); `EntryEditorPrimitive.svelte` (c08598102) | 16 |
<!-- end -->

## L. The sync checks

L132, L141, L150, L151, L178, one after another.

- **Brings:** 18,000 lines of tests that compare our sync with real FieldWorks histories.
- **When:** they list known failures, and nearly every fix above removes some of them. Early, they guard all later merges, but each fix must then shorten the lists, and its own branch doesn't. Late, take the lists from #149 as they are. I suggest late, after release 1.
- **Read closely:** nothing for users. The lists of known failures say what still differs from FieldWorks.

<!-- conflicts:L -->
**Tried:** 5 merges into release 2, 1 with conflicts, in 1 files. After all waves so far: 1 with conflicts, in 1 files.

| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |
| --- | --- | --- |
| L141 | `ReplayScenario.cs` (final state) | 1 |
<!-- end -->
