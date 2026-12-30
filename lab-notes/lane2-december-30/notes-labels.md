# Button labels: stock and notes
Branch claude/button-labels, worktree /home/user/wt/labels. Scripts in /tmp/run/lb (step.sh, carry.py, audit.py = translations lost or carried, pw.sh, all.sh, bad.sh). Vite on 5491 (pid in lb/vite.pid).
Taken from the code at 025d501a7 (before the change), by a syntax-tree scan of every translated text. Names of changes (change-labels.ts) are left out. "Now" is empty where nothing changed; texts reworded by hand (nouns that got a verb, dialogs with a noun put in) are in the commits.
Decisions: no "..." on buttons (Apple and Microsoft want it when a dialog needs input; the app mostly had none; the ux-expert advises none). "Link a ..." for links, because "Add main word" reads like making a new word; judged by one simulated reader only.
Seen, not changed: "Nearby devices" in SyncDialog.svelte is not translated; captions button in PictureViewerDialog is named "Show or hide captions" without its text; DeleteDialog still puts a noun into "Delete {0}"; TaskList and tasks prompts keep the capital of field names.

| Text before | Now | Pattern | Kind | Where |
|---|---|---|---|---|
| "{0}" was deleted while you were changing it |  | noun or phrase | label | entry-autosave.svelte.ts:62 |
| (deleted sense) |  | noun or phrase | label | ActivityItemChangePreview.svelte:136 |
| (edited) |  | noun or phrase | button or link | CommentItem.svelte:79 |
| (no headword) |  | noun or phrase | label | StudioPreview.svelte:53 |
| 1 reply |  | noun or phrase | button or link | CommentThread.svelte:106 |
| A new version of FieldWorks Lite is available. |  | noun or phrase | button or link | NotificationOutlet.svelte:45 |
| Abbreviation |  | noun or phrase | label | diff-fields.ts:33, diff-fields.ts:80 |
| Accept |  | verb | button or link | WifiSyncSection.svelte:162 |
| Account |  | noun or phrase | menu item | ProjectSidebar.svelte:194 |
| Activity |  | noun or phrase | menu item | ProjectSidebar.svelte:145 |
| Activity type |  | noun or phrase | dialog or page title | ChangeTypeFilter.svelte:172 |
| Activity type |  | noun or phrase | label (screen reader) | ChangeTypeFilter.svelte:193 |
| Activity type: {0} |  | noun or phrase | button or link (screen reader) | ChangeTypeFilter.svelte:176 |
| Activity view failed |  | noun or phrase | dialog or page title | ActivityView.svelte:231 |
| Add "{0}" |  | verb | button or link | PartsOfSpeechDialog.svelte:225 |
| Add Example | Add example | verb, capitals | button or link | EntryEditor.svelte:352 |
| Add Example | Add example | verb, capitals | dialog or page title | EntryEditor.svelte:405, EntryEditor.svelte:407 |
| Add Meaning | Add meaning | verb, capitals | button or link | AddSenseButton.svelte:12, AddSenseButton.svelte:13 |
| Add Meaning | Add meaning | verb, capitals | dialog or page title | EntryEditor.svelte:388, EntryEditor.svelte:389 |
| Add Picture | Add picture | verb, capitals | dialog or page title | EditPictureDialog.svelte:158 |
| Add Sense | Add sense | verb, capitals | button or link | AddSenseButton.svelte:12, AddSenseButton.svelte:13 |
| Add Sense | Add sense | verb, capitals | dialog or page title | EntryEditor.svelte:388, EntryEditor.svelte:389 |
| Add Word | Add word | verb, capitals | button or link | NewEntryDialog.svelte:537 |
| Add a photo |  | verb | button or link | AddWordsView.svelte:173 |
| Add anyway |  | verb | button or link | TypedWord.svelte:200 |
| Add as new meaning |  | verb | button or link | DuplicateCheck.svelte:326 |
| Add as new meaning of {0} |  | verb | button or link (screen reader) | DuplicateCheck.svelte:322 |
| Add as new sense |  | verb | button or link | DuplicateCheck.svelte:326 |
| Add as new sense of {0} |  | verb | button or link (screen reader) | DuplicateCheck.svelte:322 |
| Add audio |  | verb | button or link | OfferAudioDialog.svelte:149, audio-input.svelte:432, audio-input.svelte:459 |
| Add audio |  | verb | dialog or page title | AudioDialog.svelte:205 |
| Add audio ({0}) |  | verb | button or link | audio-input.svelte:432 |
| Add audio for another text |  | verb | button or link | TurnOnAudioButton.svelte:25 |
| Add audio for another text? |  | question | dialog or page title | OfferAudioDialog.svelte:100 |
| Add complex form |  | verb | dialog or page title | ComplexForms.svelte:87 |
| Add component |  | verb | dialog or page title | ComplexFormComponents.svelte:74 |
| Add entry |  | verb | dialog or page title | PluginWriteConfirmDialog.svelte:77 |
| Add entry |  | verb | label | plugin-api-adapter.ts:988 |
| Add entry “{0}” |  | verb | label | plugin-api-adapter.ts:988 |
| Add my version |  | verb | button or link | StudioHeader.svelte:70 |
| Add new word |  | verb | button or link | NewEntryButton.svelte:12 |
| Add or rename... | Add or rename | verb, dots | label | PartOfSpeechPicker.svelte:37 |
| Add part of | Link a whole word | verb | dialog or page title | ComplexForms.svelte:87 |
| Add this word |  | verb | button or link | TypedWord.svelte:195 |
| Add to project |  | verb | button or link | StudioHeader.svelte:70, StudioHeader.svelte:75 |
| Add variant | Link a variant | verb | dialog or page title | VariantLinks.svelte:177 |
| Add variant of | Link a main word | verb | dialog or page title | VariantLinks.svelte:177 |
| Add words |  | verb | menu item | ProjectSidebar.svelte:133 |
| Add {0} |  | verb | button or link (screen reader) | PartsOfSpeechDialog.svelte:206 |
| Added |  | noun or phrase | label | DiffMarker.svelte:6 |
| Advanced |  | noun or phrase | button or link | TroubleshootDialog.svelte:220 |
| Affixes |  | noun or phrase | label | morph-type-groups.ts:24 |
| All |  | noun or phrase | button or link | PluginsView.svelte:329 |
| All |  | noun or phrase | label | multi-select.svelte:451, DiffFieldRows.svelte:105, CustomViewWritingSystems.svelte:69 |
| All are different entries |  | noun or phrase | button or link | DuplicateSetCard.svelte:130 |
| All are different words |  | noun or phrase | button or link | DuplicateSetCard.svelte:130 |
| All authors |  | noun or phrase | button or link | ActivityFilter.svelte:99 |
| All authors |  | noun or phrase | menu item | ActivityFilter.svelte:110, ActivityFilter.svelte:112 |
| All morph types |  | noun or phrase | menu item | MorphTypeSelect.svelte:81, MorphTypeSelect.svelte:82 |
| All topics |  | noun or phrase | button or link | TopicBar.svelte:70 |
| Allow and run it |  | verb | dialog or page title | InternetPromptDialog.svelte:28 |
| Also moved: {0} |  | noun or phrase | button or link | MergeResult.svelte:207 |
| Also search definitions and examples |  | noun or phrase | menu item | SearchFilter.svelte:149 |
| Always allow for this plugin |  | verb | button or link | PluginWriteConfirmDialog.svelte:73 |
| Analysis |  | noun or phrase | label | DiffFieldRows.svelte:61 |
| Analysis writing systems |  | noun or phrase | label | diff-fields.ts:108 |
| Any Ws |  | noun or phrase, capitals | button or link | WsSelect.svelte:22 |
| Any morph type |  | noun or phrase | button or link | MorphTypeSelect.svelte:71 |
| Apply change |  | verb | dialog or page title | PluginWriteConfirmDialog.svelte:81 |
| Apply changes |  | verb | dialog or page title | PluginWriteConfirmDialog.svelte:79 |
| Ask for audio |  | verb | button or link | OfferAudioButton.svelte:69 |
| Ask questions and get help on our community forum. |  | verb | button or link | FeedbackDialog.svelte:32 |
| Ask the AI to remove it |  | verb | button or link | InternetPromptDialog.svelte:26, VersionReview.svelte:49 |
| Audio |  | noun or phrase | label | diff-fields.ts:83, CustomViewWritingSystems.svelte:29, TaskList.svelte:99 |
| Audio isn't on for this project |  | noun or phrase | dialog or page title | OfferAudioDialog.svelte:98 |
| Audio options |  | noun or phrase | button or link | audio-input.svelte:395 |
| Audio options ({0}) |  | noun or phrase | button or link | audio-input.svelte:395 |
| Auto |  | noun or phrase | menu item | SortMenu.svelte:69 |
| Back |  | verb | button or link | CommentPanel.svelte:180, SyncDialog.svelte:114 |
| Back in "To check" |  | verb | label | DuplicatesView.svelte:166 |
| Back to all tasks |  | verb | button or link (screen reader) | TaskList.svelte:327 |
| Back to plugins |  | verb | button or link | PluginRunView.svelte:184, PluginRunView.svelte:200, PluginRunView.svelte:211, PluginRunView.svelte:229, StudioHeader.svelte:66 +1 |
| Back to tasks |  | verb | button or link | DoneView.svelte:103, TaskView.svelte:72 |
| Back to tasks |  | verb | button or link (screen reader) | TasksView.svelte:82 |
| Base view |  | noun or phrase | label | diff-fields.ts:103 |
| Breadcrumb |  | noun or phrase | label (screen reader) | PluginRunView.svelte:139, StudioHeader.svelte:37 |
| Browse |  | noun or phrase | button or link | TaskList.svelte:213 |
| Browse |  | noun or phrase | menu item | ProjectSidebar.svelte:136 |
| Browse view failed |  | noun or phrase | dialog or page title | BrowseView.svelte:174 |
| Camera |  | noun or phrase | button or link | PicturesEditor.svelte:341 |
| Camera |  | noun or phrase | label | PluginsView.svelte:134 |
| Can change the dictionary |  | noun or phrase | label | NewPluginAiPanel.svelte:50 |
| Can use the internet |  | noun or phrase | label | NewPluginAiPanel.svelte:51 |
| Cancel |  | verb | button or link | CreateProjectDialog.svelte:174, GetProjectByCodeDialog.svelte:88, NameDialog.svelte:83, AudioDialog.svelte:224, select.svelte:400 +11 |
| Cancel |  | verb | button or link (screen reader) | MergeView.svelte:170 |
| Cancel |  | verb | dialog or page title | TroubleshootDialog.svelte:309, TroubleshootDialog.svelte:333 |
| Cancel |  | verb | label | SubmitOrCancel.svelte:22 |
| Caption |  | noun or phrase | label | plugin-api-adapter.ts:878 |
| Change |  | verb | button or link | CreateProjectDialog.svelte:155, AuthorNameLine.svelte:10, MergeResult.svelte:238 |
| Change entry |  | verb | label | plugin-api-adapter.ts:989 |
| Change entry “{0}” |  | verb | label | plugin-api-adapter.ts:989 |
| Change the topic |  | verb | button or link | TopicBar.svelte:48 |
| Change {0} |  | verb | button or link (screen reader) | MergeResult.svelte:238 |
| Changes can also be the result of fields being added to new versions of FieldWorks Lite. |  | noun or phrase, capitals | menu item | FwClassicSyncView.svelte:236 |
| Check again |  | noun or phrase | button or link | DuplicateSetCard.svelte:136 |
| Choose a folder | Select a folder | verb | dialog or page title | FolderPicker.svelte:51 |
| Choose a topic | Select a topic | verb | button or link | TopicBar.svelte:48 |
| Choose a topic | Select a topic | verb | dialog or page title | TopicBar.svelte:72 |
| Choose theme | Select theme | verb | button or link | ThemePicker.svelte:37 |
| Citation form |  | noun or phrase | label | plugin-api-adapter.ts:858, entity-config.ts:68 |
| Classic FieldWorks Projects | Classic FieldWorks projects | noun or phrase, capitals | label | HomeView.svelte:247 |
| Clear activity type filter |  | verb | button or link (screen reader) | ChangeTypeFilter.svelte:217 |
| Clear filter |  | verb | button or link (screen reader) | multi-select.svelte:423, select.svelte:289 |
| Clear filters |  | verb | button or link | ActivityView.svelte:341, EntriesListEmptyState.svelte:41, HiddenByFilter.svelte:20 |
| Clitics |  | noun or phrase | label | morph-type-groups.ts:25 |
| Close |  | verb | button or link | OfferAudioDialog.svelte:145, EditEntryDialog.svelte:156, StudioHeader.svelte:68, SubjectPopup.svelte:318 |
| Close |  | verb | button or link (screen reader) | x-button.svelte:14, DuplicateSummaryPill.svelte:40 |
| Close |  | verb | label (screen reader) | responsive-dialog.svelte:66, responsive-menu-content.svelte:37, responsive-popup.svelte:62 |
| Close Dictionary | Close dictionary | verb, capitals | button or link | ViewErrorBoundary.svelte:49 |
| Close Dictionary | Close dictionary | verb, capitals | menu item | ProjectSidebar.svelte:213 |
| Code |  | noun or phrase | label | diff-fields.ts:55 |
| Comment |  | noun or phrase | button or link | CommentPanel.svelte:156 |
| Commenter |  | noun or phrase | label | GetProjectByCodeDialog.svelte:43 |
| Comments |  | noun or phrase | button or link (screen reader) | EntryView.svelte:441 |
| Comments, {0} unread |  | noun or phrase | button or link (screen reader) | EntryView.svelte:440 |
| Complex Form | Complex form | noun or phrase, capitals | button or link | ComplexForms.svelte:91 |
| Complex form |  | noun or phrase | label | plugin-api-adapter.ts:866 |
| Complex form type |  | noun or phrase | label | plugin-api-adapter.ts:864 |
| Complex form types |  | noun or phrase | label | entity-config.ts:78 |
| Complex forms |  | noun or phrase | label | entity-config.ts:74, entity-config.ts:132 |
| Component |  | noun or phrase | button or link | ComplexFormComponents.svelte:78 |
| Component |  | noun or phrase | label | plugin-api-adapter.ts:865 |
| Components |  | noun or phrase | label | entity-config.ts:82 |
| Contains |  | noun or phrase | label | OpFilter.svelte:8 |
| Contexts |  | noun or phrase | label | diff-fields.ts:130 |
| Continue |  | verb | button or link | NameDialog.svelte:84, NewEntryDialog.svelte:495 |
| Conversation |  | noun or phrase | button or link | CommentPanel.svelte:125 |
| Copy |  | verb | button or link (screen reader) | replaced-text-note.svelte:22 |
| Copy message |  | verb | button or link | OfferAudioDialog.svelte:112 |
| Copy path |  | verb | button or link | TroubleshootDialog.svelte:282 |
| Copy version |  | verb | button or link | TroubleshootDialog.svelte:166 |
| Create |  | verb | button or link | CreateProjectDialog.svelte:175 |
| Create Custom View | New custom view | verb, capitals | dialog or page title | CreateCustomViewDialog.svelte:29 |
| Create Entry | Add entry | verb, capitals | button or link | NewEntryDialog.svelte:537 |
| Create Example Project | Create example project | verb, capitals | button or link | HomeView.svelte:221 |
| Create View | Create view | verb, capitals | label | CreateCustomViewDialog.svelte:33 |
| Create a new FieldWorks Lite project |  | verb | button or link | HomeView.svelte:230 |
| Create entry |  | verb | button or link | NewEntryButton.svelte:12 |
| Current |  | noun or phrase | menu item | ProjectDropdown.svelte:105 |
| Current version |  | noun or phrase | button or link | StudioPreview.svelte:64 |
| Current word |  | noun or phrase | label (screen reader) | WordCard.svelte:13 |
| Custom |  | noun or phrase | label | CustomViewWritingSystems.svelte:70 |
| Custom view |  | noun or phrase | label | ManageCustomViewsDialog.svelte:66 |
| Dark |  | noun or phrase | button or link | ThemePicker.svelte:101 |
| Dashboard |  | noun or phrase | menu item | ProjectSidebar.svelte:135 |
| Dashboard failed to load |  | noun or phrase | dialog or page title | DashboardView.svelte:144 |
| Decline |  | verb | button or link | WifiSyncSection.svelte:163 |
| Definition |  | noun or phrase | label | plugin-api-adapter.ts:869, entity-config.ts:117 |
| Delete |  | verb | menu item | HomeView.svelte:210, PictureActionsMenu.svelte:37, PluginsView.svelte:300 |
| Delete Entry | Delete entry | verb, capitals | menu item | EntryMenu.svelte:95 |
| Delete Picture | Delete picture | verb, capitals | button or link | EditPictureDialog.svelte:189 |
| Delete Word | Delete word | verb, capitals | menu item | EntryMenu.svelte:95 |
| Delete {0} |  | verb | button or link | DeleteDialog.svelte:89, EntityListItemActions.svelte:53, ManageCustomViewsDialog.svelte:129 |
| Delete {0} |  | verb | button or link (screen reader) | ManageCustomViewsDialog.svelte:130 |
| Delete {0} |  | verb | dialog or page title | DeleteDialog.svelte:67 |
| Deleted custom field |  | noun or phrase | label | DiffFieldRows.svelte:78 |
| Deleted later |  | noun or phrase | tab | ActivityItem.svelte:189 |
| Describe your plugin |  | noun or phrase | label (screen reader) | NewPluginAiPanel.svelte:35 |
| Description |  | noun or phrase | label | diff-fields.ts:34, diff-fields.ts:114, diff-fields.ts:126 |
| Detailed logging |  | noun or phrase | label | TroubleshootDialog.svelte:191 |
| Details |  | noun or phrase | tab | ActivityItem.svelte:197 |
| Dictionaries |  | noun or phrase | dialog or page title | HomeView.svelte:121 |
| Dictionary |  | noun or phrase | menu item | ProjectSidebar.svelte:129 |
| Direction |  | noun or phrase | label (screen reader) | MergeResult.svelte:107 |
| Discard |  | verb | button or link | AudioDialog.svelte:241, audio-editor.svelte:110, StudioHeader.svelte:73, StudioHeader.svelte:78, TroubleshootDialog.svelte:261 |
| Discard this audio? |  | question | dialog or page title | AudioDialog.svelte:236 |
| Display as |  | noun or phrase | label | entity-config.ts:68 |
| Don't allow |  | verb | dialog or page title | PluginWriteConfirmDialog.svelte:70 |
| Don't delete |  | verb | button or link | DeleteDialog.svelte:88 |
| Don't discard |  | verb | button or link | AudioDialog.svelte:240 |
| Don't run it |  | verb | dialog or page title | InternetPromptDialog.svelte:24 |
| Don't show this again |  | verb | button or link | OfferAudioDialog.svelte:141 |
| Done |  | noun or phrase | button or link | ChangeTypeFilter.svelte:181, ChangeTypeFilter.svelte:206, multi-select.svelte:394, multi-select.svelte:531, TaskView.svelte:82 |
| Download |  | verb | button or link | audio-editor.svelte:107, SourcePanel.svelte:26 |
| Download |  | verb | label | NotificationOutlet.svelte:49 |
| Download |  | verb | menu item | PictureActionsMenu.svelte:35 |
| Download Picture | Download picture | verb, capitals | button or link | EditPictureDialog.svelte:181 |
| Download Update | Download update | verb, capitals | button or link | UpdateDialogContent.svelte:107 |
| Download page |  | verb | button or link | UpdateDialog.svelte:102 |
| Download project by project code |  | verb | dialog or page title | GetProjectByCodeDialog.svelte:62 |
| Download prompt |  | verb | button or link | ChangeAiPanel.svelte:27, NewPluginAiPanel.svelte:62 |
| Download unlisted project |  | verb | button or link | Server.svelte:176 |
| Download {0} |  | verb | button or link | GetProjectByCodeDialog.svelte:90 |
| Downloading update... |  | running | button or link | UpdateDialogContent.svelte:53 |
| Draft |  | noun or phrase | button or link | CommentThread.svelte:102 |
| Draft, only you can see it |  | noun or phrase | label | StudioHeader.svelte:20 |
| Duplicate |  | verb | menu item | PluginsView.svelte:295 |
| Edit |  | verb | button or link | EditEntryDialog.svelte:157, CommentItem.svelte:119, PluginsView.svelte:274 |
| Edit |  | verb | menu item | PictureActionsMenu.svelte:33 |
| Edit |  | verb | tab | PluginStudioView.svelte:96 |
| Edit Custom View | Edit custom view | verb, capitals | dialog or page title | EditCustomViewDialog.svelte:30 |
| Edit Entry | Edit entry | verb, capitals | label | EntryActionsButton.svelte:31 |
| Edit Picture | Edit picture | verb, capitals | dialog or page title | EditPictureDialog.svelte:158 |
| Edit Word | Edit word | verb, capitals | label | EntryActionsButton.svelte:31 |
| Edit comment |  | verb | label (screen reader) | CommentItem.svelte:93 |
| Edit complex form |  | verb | label | ActivityItemChangePreview.svelte:115 |
| Edit component |  | verb | label | ActivityItemChangePreview.svelte:114 |
| Edit custom field of entry |  | verb | label | change-labels.ts:34 |
| Edit custom field of example |  | verb | label | change-labels.ts:64 |
| Edit custom field of meaning |  | verb | label | change-labels.ts:52 |
| Edit custom field of sense |  | verb | label | change-labels.ts:52 |
| Edit custom field of word |  | verb | label | change-labels.ts:34 |
| Edit main entry |  | verb | label | ActivityItemChangePreview.svelte:112 |
| Edit main word |  | verb | label | ActivityItemChangePreview.svelte:112 |
| Edit variant |  | verb | label | ActivityItemChangePreview.svelte:111 |
| Edit whole word |  | verb | label | ActivityItemChangePreview.svelte:115 |
| Edit {0} |  | verb | button or link | ManageCustomViewsDialog.svelte:119 |
| Edit {0} |  | verb | button or link (screen reader) | ManageCustomViewsDialog.svelte:120 |
| Editor |  | noun or phrase | label | GetProjectByCodeDialog.svelte:41 |
| Editor Lite |  | noun or phrase | label | GetProjectByCodeDialog.svelte:42 |
| Ends with |  | noun or phrase | label | OpFilter.svelte:9 |
| Entries missing... |  | noun or phrase, dots | button or link | MissingSelect.svelte:25 |
| Entry |  | noun or phrase | button or link | EntryOrSenseItemList.svelte:43, EntryOrSensePicker.svelte:335 |
| Entry |  | noun or phrase | label | EditEntryDialog.svelte:29, entity-config.ts:56, EntryMenu.svelte:52 |
| Entry fields |  | noun or phrase | label | diff-fields.ts:104 |
| Entry menu |  | noun or phrase | label | PluginsView.svelte:135 |
| Entry or sense: |  | noun or phrase | button or link | EntryOrSensePicker.svelte:280 |
| Entry the plugin starts from |  | noun or phrase | button or link | StudioPreview.svelte:76 |
| Equals |  | noun or phrase | label | OpFilter.svelte:10 |
| Example |  | noun or phrase | label | plugin-api-adapter.ts:873, entity-config.ts:141 |
| Example fields |  | noun or phrase | label | diff-fields.ts:106 |
| Example sentence |  | noun or phrase | label | EntryEditor.svelte:213, tasks-service.ts:247 |
| Example sentences |  | noun or phrase | label | MissingSelect.svelte:10 |
| Example translations |  | noun or phrase | label | MissingSelect.svelte:11 |
| Example, not in this project |  | noun or phrase | label | StudioHeader.svelte:18 |
| Exemplars |  | noun or phrase | label | diff-fields.ts:85 |
| Exit fullscreen |  | verb | button or link | PluginRunView.svelte:239 |
| Exit fullscreen |  | verb | button or link (screen reader) | PluginRunView.svelte:240 |
| Export |  | verb | menu item | PluginsView.svelte:284 |
| Feedback & Support | Feedback & support | noun or phrase, capitals | dialog or page title | FeedbackDialog.svelte:16 |
| Feedback & Support | Feedback & support | noun or phrase, capitals | menu item | HomeView.svelte:154, ProjectSidebar.svelte:241 |
| Field |  | noun or phrase | label | FieldSelect.svelte:25 |
| FieldWorks Lite has been updated. Restart to finish installing. |  | noun or phrase | button or link | NotificationOutlet.svelte:53 |
| File |  | noun or phrase | label | diff-fields.ts:127, plugin-api-adapter.ts:879 |
| File size |  | noun or phrase | label | diff-fields.ts:128 |
| Fill in Display as |  | noun or phrase, capitals | label | tasks-service.ts:224 |
| Fill in Word or Display as |  | noun or phrase, capitals | label | tasks-service.ts:188 |
| Filter By | Filter by | noun or phrase, capitals | label | OpFilter.svelte:28 |
| Filter examples |  | noun or phrase | label (screen reader) | PluginsView.svelte:320 |
| Filters |  | noun or phrase | dialog or page title | SearchFilter.svelte:121 |
| Filters |  | noun or phrase | label (screen reader) | ActiveFilters.svelte:87 |
| Find a topic |  | verb | label (screen reader) | TopicBar.svelte:75 |
| Find nearby devices |  | verb | button or link | WifiSyncSection.svelte:262 |
| Finish |  | verb | button or link | ReviewList.svelte:36 |
| Font |  | noun or phrase | label | diff-fields.ts:84 |
| For any other inquiries, feel free to send us an email. |  | noun or phrase | button or link | FeedbackDialog.svelte:56 |
| Form |  | noun or phrase | label | diff-fields.ts:92 |
| From a USB drive or shared folder |  | noun or phrase | button or link | OpenFromFolderItem.svelte:85 |
| Fullscreen |  | noun or phrase | button or link | PluginRunView.svelte:167 |
| Fullscreen |  | noun or phrase | button or link (screen reader) | PluginRunView.svelte:167 |
| Get project from folder... | Get project from folder | verb, dots | button or link | OpenFromFolderItem.svelte:84 |
| Get support |  | verb | button or link | FeedbackDialog.svelte:30 |
| Gloss |  | noun or phrase | label | plugin-api-adapter.ts:868, entity-config.ts:111 |
| Go back |  | verb | button or link | PluginConsentCard.svelte:67 |
| Go back to the previous version |  | verb | button or link | ChangeAiPanel.svelte:38 |
| Go to "To check" |  | verb | button or link | DuplicatesView.svelte:246 |
| Go to Entry | Go to entry | verb, capitals | label | EntryActionsButton.svelte:32 |
| Go to Word | Go to word | verb, capitals | label | EntryActionsButton.svelte:32 |
| Go to complex form |  | verb | label | ActivityItemChangePreview.svelte:115 |
| Go to component |  | verb | label | ActivityItemChangePreview.svelte:114 |
| Go to entry |  | verb | button or link | DuplicateCheck.svelte:335 |
| Go to home page |  | verb | button or link | DotnetProjectView.svelte:147, NotOnLexbox.svelte:29 |
| Go to letter |  | verb | button or link | LetterFinder.svelte:114 |
| Go to letter |  | verb | dialog or page title | LetterFinder.svelte:103 |
| Go to letter |  | verb | label (screen reader) | LetterFinder.svelte:126 |
| Go to letter, now at {0} |  | verb | button or link (screen reader) | LetterFinder.svelte:115 |
| Go to main entry |  | verb | label | ActivityItemChangePreview.svelte:112 |
| Go to main word |  | verb | label | ActivityItemChangePreview.svelte:112 |
| Go to variant |  | verb | label | ActivityItemChangePreview.svelte:111 |
| Go to whole word |  | verb | label | ActivityItemChangePreview.svelte:115 |
| Go to word |  | verb | button or link | DuplicateCheck.svelte:335 |
| Go to {0} |  | verb | button or link | EntryOrSenseItemList.svelte:43, MergeView.svelte:183, MergedEntryAlert.svelte:57 |
| Got it |  | noun or phrase | button or link | TaskList.svelte:238 |
| Grammatical info. |  | noun or phrase | label | entity-config.ts:123 |
| Handle content with cultural care |  | noun or phrase | label | NewPluginAiPanel.svelte:52 |
| Help |  | noun or phrase | label | FieldHelpIcon.svelte:18 |
| Help & More | Help & more | noun or phrase, capitals | button or link | ProjectSidebar.svelte:224 |
| Hide |  | verb | label | EditorViewOptions.svelte:23 |
| Hide items below {0} |  | verb | button or link (screen reader) | tree-expander.svelte:22 |
| Hide player |  | verb | menu item | audio-input.svelte:382 |
| Hide unchanged fields |  | verb | button or link | DiffCollapsed.svelte:27 |
| History |  | noun or phrase | button or link | ActivityItem.svelte:171 |
| History |  | noun or phrase | dialog or page title | HistoryView.svelte:125 |
| History |  | noun or phrase | menu item | EntryMenu.svelte:105 |
| History of {0} |  | noun or phrase | button or link | EntityListItemActions.svelte:49 |
| Homograph number |  | noun or phrase | label | plugin-api-adapter.ts:862 |
| How tasks work |  | noun or phrase | button or link | TaskList.svelte:225 |
| I understand that this can't be undone |  | noun or phrase | label | DeleteDialog.svelte:84 |
| Ignore diacritics |  | verb | button or link | EntriesListEmptyState.svelte:35 |
| Import |  | verb | button or link | HomeView.svelte:261 |
| In this project |  | noun or phrase | label | StudioHeader.svelte:17 |
| Include subdomains |  | noun or phrase | label | SearchFilter.svelte:181 |
| Install Update | Install update | verb, capitals | button or link | UpdateDialogContent.svelte:99 |
| Installing Update... | Installing update... | running, capitals | button or link | UpdateDialogContent.svelte:56 |
| Internet |  | noun or phrase | label | PluginsView.svelte:132 |
| Join |  | verb | button or link | WifiSyncSection.svelte:277, WifiSyncSection.svelte:286 |
| Join them |  | verb | button or link | MergeResult.svelte:157 |
| Keep editing |  | verb | dialog or page title | LeaveDialog.svelte:22 |
| Keep going |  | verb | button or link | DoneView.svelte:101 |
| Keep it |  | verb | button or link | VersionReview.svelte:51 |
| Keep previewing |  | verb | dialog or page title | PluginWriteConfirmDialog.svelte:68 |
| Keep the other entry |  | verb | button or link | MergeResult.svelte:111 |
| Keep the other word |  | verb | button or link | MergeResult.svelte:111 |
| Later |  | noun or phrase | button or link | DuplicateSetCard.svelte:134 |
| Later changes |  | noun or phrase | tab | ActivityItem.svelte:193 |
| Learn more |  | noun or phrase | button or link | HomeView.svelte:278 |
| Leave |  | verb | button or link | WifiSyncSection.svelte:231 |
| Leave |  | verb | dialog or page title | LeaveDialog.svelte:23 |
| Leave without saving? |  | question | dialog or page title | LeaveDialog.svelte:12 |
| Let this version use the internet? |  | question | dialog or page title | InternetPromptDialog.svelte:13 |
| Lexeme form |  | noun or phrase | label | entity-config.ts:58 |
| Lexeme form or Citation form |  | noun or phrase, capitals | label | tasks-service.ts:178 |
| Light |  | noun or phrase | button or link | ThemePicker.svelte:92 |
| Literal meaning |  | noun or phrase | label | plugin-api-adapter.ts:859, entity-config.ts:94 |
| Load |  | verb | button or link | MediaFileDetail.svelte:320, MediaManagerView.svelte:225 |
| Load all |  | verb | button or link | MediaManagerView.svelte:145 |
| Load picture |  | verb | label | PictureImage.svelte:74 |
| Loading activity |  | noun or phrase | label (screen reader) | ActivityView.svelte:256, ActivityView.svelte:370 |
| Loading audio |  | noun or phrase | label | audio-input.svelte:324 |
| Loading audio ({0}) |  | noun or phrase | label | audio-input.svelte:324 |
| Loading... |  | running | label (screen reader) | EntriesList.svelte:784 |
| Local |  | noun or phrase | label | HomeView.svelte:178 |
| Local and remote |  | noun or phrase | label | media-file-utils.ts:25 |
| Local only |  | noun or phrase | label | media-file-utils.ts:21 |
| Login | Log in | noun or phrase | button or link | FwClassicSyncView.svelte:207, FwLiteSyncView.svelte:187 |
| Login to see projects | Log in to see projects | noun or phrase | button or link | LoginButton.svelte:89 |
| Logout | Log out | noun or phrase | menu item | LoginButton.svelte:83 |
| Louw-Nida codes |  | noun or phrase | label | diff-fields.ts:58 |
| Made with ❤️ from 🇦🇹 🇹🇭 🇺🇸 |  | noun or phrase | menu item | ProjectSidebar.svelte:268 |
| Main publication |  | noun or phrase | label | diff-fields.ts:63 |
| Make a suggestion |  | verb | button or link | FeedbackDialog.svelte:21 |
| Make it your own with AI |  | verb | button or link | AboutPanel.svelte:54 |
| Manage Custom Views | Manage custom views | verb, capitals | dialog or page title | ManageCustomViewsDialog.svelte:78 |
| Manage custom views |  | verb | button or link | ManageCustomViewsButton.svelte:24 |
| Manager |  | noun or phrase | label | GetProjectByCodeDialog.svelte:40 |
| Mark all as read |  | verb | button or link | UnreadCommentBar.svelte:76 |
| Marked as not duplicates |  | noun or phrase | label | DuplicatesView.svelte:164 |
| Match diacritics exactly |  | noun or phrase | label | SearchFilter.svelte:140 |
| Meaning |  | noun or phrase | button or link | EntryOrSensePicker.svelte:335, AddSenseFab.svelte:15 |
| Meaning |  | noun or phrase | label | NewEntryDialog.svelte:277, EntryEditor.svelte:201, entity-config.ts:109 |
| Media Manager | Media manager | noun or phrase, capitals | menu item | ProjectSidebar.svelte:151 |
| Media file details |  | noun or phrase | dialog or page title | MediaManagerView.svelte:257 |
| Merge entries |  | verb | button or link | MergeView.svelte:229 |
| Merge with... |  | verb, dots | menu item | EntryMenu.svelte:100 |
| Merge words |  | verb | button or link | MergeView.svelte:229 |
| Merge {0} with... |  | verb, dots | dialog or page title | MergePicker.svelte:83 |
| Merge... | Merge | verb, dots | button or link | DuplicateSetCard.svelte:128 |
| Microphone |  | noun or phrase | label | PluginsView.svelte:133 |
| Microphone hidden on this device |  | noun or phrase | button or link | OfferAudioButton.svelte:44 |
| Missing: {0} |  | noun or phrase | button or link | MissingSelect.svelte:25 |
| Missing: {0} |  | noun or phrase | label | ActiveFilters.svelte:65 |
| More |  | noun or phrase | menu item | PluginsView.svelte:278 |
| More fields |  | noun or phrase | menu item | MoreFieldsMenu.svelte:40 |
| More options |  | noun or phrase | button or link (screen reader) | EntryActionsButton.svelte:67 |
| More options |  | noun or phrase | label | responsive-menu-trigger.svelte:28 |
| More options for {0} |  | noun or phrase | button or link (screen reader) | EntryActionsButton.svelte:67 |
| Morph type |  | noun or phrase | label | plugin-api-adapter.ts:861, entity-config.ts:64 |
| Move |  | verb | menu item | reorderer-trigger.svelte:42, ItemListItem.svelte:92 |
| Move {0} |  | verb | button or link (screen reader) | CustomViewCustomFields.svelte:84 |
| Move {0} |  | verb | label | EntityListItemActions.svelte:44 |
| Moved |  | noun or phrase | label | DiffMarker.svelte:6 |
| Moved to "Later" |  | noun or phrase | label | DuplicatesView.svelte:165 |
| Name |  | noun or phrase | label | diff-fields.ts:32, diff-fields.ts:79, diff-fields.ts:102, diff-fields.ts:113, diff-fields.ts:125 |
| New |  | New + noun | button or link | PrimaryNewEntryButton.svelte:60 |
| New Custom View | New custom view | New + noun, capitals | button or link | ManageCustomViewsDialog.svelte:84 |
| New Entry | New entry | New + noun, capitals | button or link | PrimaryNewEntryButton.svelte:62 |
| New Entry | New entry | New + noun, capitals | dialog or page title | NewEntryDialog.svelte:479 |
| New Project | New project | New + noun, capitals | dialog or page title | CreateProjectDialog.svelte:115 |
| New Project (Local only) | New project (local only) | New + noun, capitals | button or link | HomeView.svelte:229 |
| New Word | New word | New + noun, capitals | button or link | PrimaryNewEntryButton.svelte:62 |
| New Word | New word | New + noun, capitals | dialog or page title | NewEntryDialog.svelte:479 |
| New plugin |  | New + noun | button or link | PluginsView.svelte:176 |
| New plugin |  | New + noun | label | PluginStudioView.svelte:75 |
| New version |  | New + noun | button or link | StudioPreview.svelte:67 |
| Next |  | noun or phrase | button or link | SubjectPopup.svelte:322 |
| Next picture |  | noun or phrase | button or link (screen reader) | PictureViewerDialog.svelte:131 |
| Next topic: {0} |  | noun or phrase | button or link | TopicBar.svelte:60 |
| No |  | noun or phrase | label | DiffFieldRows.svelte:59 |
| No authors |  | noun or phrase | button or link | ActivityFilter.svelte:101 |
| No later changes |  | noun or phrase | tab | ActivityItem.svelte:191 |
| No server configured |  | noun or phrase | button or link | SyncMethodList.svelte:81 |
| No topic |  | noun or phrase | button or link | TopicBar.svelte:58 |
| Not duplicates |  | noun or phrase | button or link | DuplicateSetCard.svelte:130 |
| Not equal |  | noun or phrase | label | OpFilter.svelte:11 |
| Not logged in |  | noun or phrase | button or link | SyncMethodList.svelte:79 |
| Not logged in |  | noun or phrase | label | PictureImage.svelte:85 |
| Not now |  | noun or phrase | button or link | OfferAudioDialog.svelte:147 |
| Not saved |  | noun or phrase | label (screen reader) | WordCard.svelte:31 |
| Note |  | noun or phrase | label | plugin-api-adapter.ts:860, entity-config.ts:99 |
| OCM codes |  | noun or phrase | label | diff-fields.ts:57 |
| Observer |  | noun or phrase | label | GetProjectByCodeDialog.svelte:44 |
| Offline. Your changes are saved on this device. |  | noun or phrase | button or link | SyncMethodList.svelte:77 |
| Open |  | verb | button or link | TroubleshootDialog.svelte:285 |
| Open |  | verb | label | Server.svelte:55 |
| Open in FieldWorks |  | verb | button or link | OpenInFieldWorksButton.svelte:65 |
| Open in Google Play |  | verb | button or link | UpdateDialog.svelte:83 |
| Open in browser |  | verb | label | LoginButton.svelte:44 |
| Open in new Window | Open in new window | verb, capitals | menu item | EntryActionsButton.svelte:81, EntryOrSenseItemList.svelte:50, EntryMenu.svelte:110 |
| Open in {0} |  | verb | menu item | EntryMenu.svelte:122 |
| Open log file |  | verb | button or link | TroubleshootDialog.svelte:181 |
| Opt out of analytics |  | noun or phrase | button or link | PrivacyDialog.svelte:45 |
| Other |  | noun or phrase | label | morph-type-groups.ts:27 |
| Part of |  | noun or phrase | button or link | ComplexForms.svelte:91 |
| Part of |  | noun or phrase | label | entity-config.ts:74, entity-config.ts:132 |
| Part of "{0}" was removed or moved while you were changing it |  | noun or phrase | label | entry-autosave.svelte.ts:63 |
| Part of speech |  | noun or phrase | label | plugin-api-adapter.ts:870, plugin-api-adapter.ts:871, entity-config.ts:123, MissingSelect.svelte:7 |
| Parts of speech |  | noun or phrase | dialog or page title | PartsOfSpeechDialog.svelte:120 |
| Paste HTML |  | verb | label | SourcePanel.svelte:33 |
| Paste the AI's reply |  | verb | label | ChangeAiPanel.svelte:34, NewPluginAiPanel.svelte:67 |
| Pause |  | verb | button or link | audio-editor.svelte:117, WordCard.svelte:17 |
| Permissions |  | noun or phrase | label | diff-fields.ts:129 |
| Phone width |  | noun or phrase | button or link | StudioPreview.svelte:90 |
| Photo without a word |  | noun or phrase | button or link (screen reader) | AddWordsView.svelte:134 |
| Pick Grammatical info. | Select Grammatical info. | verb, capitals | label | tasks-service.ts:145 |
| Pick a Part of speech | Select a Part of speech | verb, capitals | label | tasks-service.ts:145 |
| Pick an entry | Select an entry | verb | label | StudioPreview.svelte:53 |
| Pick one or more Semantic domains | Select one or more Semantic domains | verb, capitals | label | tasks-service.ts:159 |
| Picture |  | noun or phrase | button or link | PicturesEditor.svelte:331 |
| Picture |  | noun or phrase | dialog or page title | PictureViewerDialog.svelte:90 |
| Picture |  | noun or phrase | label | PicturesEditor.svelte:220, plugin-api-adapter.ts:877 |
| Picture actions |  | noun or phrase | menu item (screen reader) | PictureActionsMenu.svelte:28 |
| Picture not found |  | noun or phrase | label | PictureImage.svelte:81 |
| Pictures |  | noun or phrase | label | entity-config.ts:136, MissingSelect.svelte:12 |
| Pinned |  | noun or phrase | label | EditorViewOptions.svelte:24 |
| Play |  | verb | button or link | audio-editor.svelte:117, WordCard.svelte:17 |
| Plugin |  | noun or phrase | label | PluginsView.svelte:85, PluginStudioView.svelte:75, DetailsPanel.svelte:15 |
| Plugin |  | noun or phrase | label (screen reader) | PluginStudioView.svelte:111 |
| Plugin HTML |  | noun or phrase | label (screen reader) | SourcePanel.svelte:38 |
| Plugin wants to add an entry |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:42 |
| Plugin wants to change an entry |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:46 |
| Plugin wants to make {0} |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:44 |
| Plugins |  | noun or phrase | button or link | PluginRunView.svelte:141, StudioHeader.svelte:39 |
| Plugins |  | noun or phrase | menu item | ProjectSidebar.svelte:148 |
| Possible duplicates |  | noun or phrase | menu item | ProjectSidebar.svelte:141 |
| Postfix |  | noun or phrase | label | diff-fields.ts:71 |
| Prefix |  | noun or phrase | label | diff-fields.ts:70 |
| Preview |  | noun or phrase | label (screen reader) | PluginStudioView.svelte:103 |
| Preview |  | noun or phrase | tab | PluginStudioView.svelte:95, EntryListViewOptions.svelte:40 |
| Preview with entry |  | noun or phrase | dialog or page title | StudioPreview.svelte:74 |
| Preview: the plugin would add an entry |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:35 |
| Preview: the plugin would change an entry |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:39 |
| Preview: the plugin would make {0} |  | noun or phrase | dialog or page title | PluginWriteConfirmDialog.svelte:37 |
| Previous picture |  | noun or phrase | button or link (screen reader) | PictureViewerDialog.svelte:122 |
| Privacy |  | noun or phrase | dialog or page title | PrivacyDialog.svelte:35 |
| Privacy |  | noun or phrase | menu item | HomeView.svelte:157, ProjectSidebar.svelte:247 |
| Progress |  | noun or phrase | label (screen reader) | SubjectPopup.svelte:259 |
| Project |  | noun or phrase | label | HomeView.svelte:63 |
| Prompt options |  | noun or phrase | button or link | NewPluginAiPanel.svelte:42 |
| Publication |  | noun or phrase | label | MissingSelect.svelte:8 |
| Publish Entry in | Publish entry in | noun or phrase, capitals | label | entity-config.ts:104 |
| Publish Word in | Publish word in | noun or phrase, capitals | label | entity-config.ts:104 |
| Publish in |  | noun or phrase | label | plugin-api-adapter.ts:863 |
| Put the word back |  | verb | button or link | AddWordsView.svelte:127 |
| Read-only |  | noun or phrase | button or link | ReadonlyChip.svelte:19 |
| Read-only |  | noun or phrase | button or link (screen reader) | ReadonlyChip.svelte:15 |
| Read-only |  | noun or phrase | label | ProjectDropdown.svelte:126 |
| Read-only |  | noun or phrase | label (screen reader) | ProjectDropdown.svelte:126 |
| Rebuild |  | verb | dialog or page title | TroubleshootDialog.svelte:310, TroubleshootDialog.svelte:334 |
| Rebuild search index |  | verb | button or link | TroubleshootDialog.svelte:229 |
| Rebuild search index? |  | question | dialog or page title | TroubleshootDialog.svelte:320 |
| Rebuild snapshots |  | verb | button or link | TroubleshootDialog.svelte:232 |
| Rebuild snapshots? |  | question | dialog or page title | TroubleshootDialog.svelte:296 |
| Record Display as |  | verb, capitals | label | tasks-service.ts:223 |
| Record Word or Display as |  | verb, capitals | label | tasks-service.ts:187 |
| Record a Citation form |  | verb, capitals | label | tasks-service.ts:223 |
| Record a Definition |  | verb, capitals | label | tasks-service.ts:131 |
| Record a Gloss |  | verb, capitals | label | tasks-service.ts:115 |
| Record a Lexeme form |  | verb, capitals | label | tasks-service.ts:205 |
| Record a Lexeme form or Citation form |  | verb, capitals | label | tasks-service.ts:187 |
| Record a Translation of the Example sentence |  | verb, capitals | label | tasks-service.ts:286 |
| Record a Word |  | verb, capitals | label | tasks-service.ts:205 |
| Record a word |  | verb | button or link (screen reader) | AddWordsView.svelte:165 |
| Record an Example sentence |  | verb, capitals | label | tasks-service.ts:257 |
| Recorded word |  | noun or phrase | button or link (screen reader) | AddWordsView.svelte:134 |
| Recording |  | noun or phrase | label | merge-labels.ts:54 |
| Reference |  | noun or phrase | label | plugin-api-adapter.ts:876, entity-config.ts:152 |
| Refresh |  | verb | button or link | MediaManagerView.svelte:162 |
| Refresh Projects | Refresh projects | verb, capitals | button or link | Server.svelte:126 |
| Refresh local projects |  | verb | button or link | HomeView.svelte:180 |
| Release notes |  | noun or phrase | button or link | UpdateDialog.svelte:112 |
| Reload |  | verb | button or link | StudioPreview.svelte:93 |
| Reload plugin |  | verb | button or link | PluginRunView.svelte:165 |
| Remote only |  | noun or phrase | label | media-file-utils.ts:23 |
| Remove |  | verb | menu item | ItemListItem.svelte:104 |
| Remove audio |  | verb | menu item | audio-input.svelte:374 |
| Remove filter: {0} |  | verb | button or link (screen reader) | ActiveFilters.svelte:90 |
| Remove from project |  | verb | button or link | DetailsPanel.svelte:38 |
| Remove meaning |  | verb | button or link | NewEntryDialog.svelte:509 |
| Remove sense |  | verb | button or link | NewEntryDialog.svelte:509 |
| Remove this word |  | verb | button or link | WordCard.svelte:25 |
| Removed |  | noun or phrase | label | DiffMarker.svelte:6 |
| Rename part of speech |  | verb | dialog or page title | PartsOfSpeechDialog.svelte:120 |
| Rename {0} |  | verb | button or link | PartsOfSpeechDialog.svelte:186 |
| Rename {0} |  | verb | button or link (screen reader) | PartsOfSpeechDialog.svelte:187 |
| Reopen |  | verb | button or link | CommentPanel.svelte:194, CommentThread.svelte:162 |
| Reopen |  | verb | button or link (screen reader) | CommentThread.svelte:149 |
| Reopen |  | verb | label | OpenInFieldWorksButton.svelte:39 |
| Reopen conversation |  | verb | label | change-labels.ts:134 |
| Replace Picture | Replace picture | verb, capitals | button or link | EditPictureDialog.svelte:185 |
| Replace audio |  | verb | menu item | audio-input.svelte:371 |
| Reply |  | verb | button or link | CommentReplyInput.svelte:112 |
| Reply |  | verb | button or link (screen reader) | CommentReplyInput.svelte:86 |
| Report a technical problem |  | verb | button or link | FeedbackDialog.svelte:40 |
| Require approval for edits |  | verb | menu item | PluginsView.svelte:289 |
| Requires |  | noun or phrase | label | diff-fields.ts:131 |
| Reset |  | verb | button or link | ChangeTypeFilter.svelte:204, ChangeTypeFilter.svelte:210, SearchFilter.svelte:129 |
| Reset to view defaults |  | verb | button or link | SearchFilter.svelte:128 |
| Resolve |  | verb | button or link | CommentPanel.svelte:194, CommentThread.svelte:162 |
| Resolve |  | verb | button or link (screen reader) | CommentThread.svelte:149 |
| Resolve conversation |  | verb | label | change-labels.ts:134 |
| Resolved |  | noun or phrase | label | DiffFieldRows.svelte:63 |
| Restart |  | verb | button or link | UpdateDialogContent.svelte:89 |
| Restart |  | verb | label | NotificationOutlet.svelte:55 |
| Restore |  | verb | button or link | DeletedEntryAlert.svelte:47, RestoreEntryButton.svelte:31, RestoreVersion.svelte:120 |
| Restore |  | verb | button or link (screen reader) | RestoreEntryButton.svelte:30 |
| Restore |  | verb | label | deleted-notice.ts:42 |
| Restore this version |  | verb | button or link | HistoryView.svelte:181 |
| Restore this version? |  | question | dialog or page title | RestoreVersion.svelte:62 |
| Results |  | noun or phrase | label (screen reader) | MergePicker.svelte:91 |
| Review what you filled in |  | verb | button or link | DoneView.svelte:104 |
| Run |  | verb | button or link | PluginsView.svelte:272 |
| Run it |  | verb | button or link | StudioHeader.svelte:65 |
| Run plugin |  | verb | button or link | PluginConsentCard.svelte:68 |
| Run this plugin? |  | question | dialog or page title | PluginConsentCard.svelte:29 |
| Same headword |  | noun or phrase | label | DuplicateCheck.svelte:210 |
| Same lexeme form |  | noun or phrase | label | DuplicateCheck.svelte:209 |
| Same meaning as... |  | noun or phrase, dots | button or link | MergeResult.svelte:188 |
| Same sense as... |  | noun or phrase, dots | button or link | MergeResult.svelte:188 |
| Same word |  | noun or phrase | label | DuplicateCheck.svelte:209, DuplicateCheck.svelte:210 |
| Save |  | verb | button or link | NameDialog.svelte:84, CommentItem.svelte:100, PartsOfSpeechDialog.svelte:153 |
| Save As | Save as | verb, capitals | menu item | audio-input.svelte:378 |
| Save View | Save view | verb, capitals | label | EditCustomViewDialog.svelte:34 |
| Save and apply |  | verb | button or link | TroubleshootDialog.svelte:258 |
| Save as |  | verb | button or link | MediaFileDetail.svelte:263 |
| Save audio |  | verb | button or link | AudioDialog.svelte:226 |
| Save for the team |  | verb | button or link | StudioHeader.svelte:80 |
| Saving |  | noun or phrase | label (screen reader) | WordCard.svelte:29 |
| See all {0} examples |  | noun or phrase | button or link | PluginsView.svelte:363 |
| Select file |  | verb | button or link | audio-provider.svelte:94, audio-provider.svelte:98 |
| Select {0} |  | verb | button or link | EntryOrSensePicker.svelte:335 |
| Selected |  | noun or phrase | label | multi-select.svelte:442 |
| Semantic domain |  | noun or phrase | label | plugin-api-adapter.ts:872, MissingSelect.svelte:6 |
| Semantic domains |  | noun or phrase | label | entity-config.ts:128 |
| Send us a message |  | verb | button or link | FeedbackDialog.svelte:53 |
| Sense |  | noun or phrase | button or link | EntryOrSensePicker.svelte:335, AddSenseFab.svelte:15 |
| Sense |  | noun or phrase | label | NewEntryDialog.svelte:277, EntryEditor.svelte:201, plugin-api-adapter.ts:867, entity-config.ts:109 |
| Sense fields |  | noun or phrase | label | diff-fields.ts:105 |
| Senses |  | noun or phrase | label | MissingSelect.svelte:9 |
| Sentence |  | noun or phrase | label | plugin-api-adapter.ts:874, entity-config.ts:143 |
| Separate |  | verb | button or link | MergeResult.svelte:178 |
| Separate {0} |  | verb | button or link (screen reader) | MergeResult.svelte:178 |
| Settings |  | noun or phrase | menu item | ProjectSidebar.svelte:200 |
| Share ideas and vote on new features or improvements. |  | verb | button or link | FeedbackDialog.svelte:23 |
| Share log file |  | verb | button or link | TroubleshootDialog.svelte:177 |
| Share on {0} ({1}) |  | verb | button or link | WifiSyncSection.svelte:251 |
| Share project data file |  | verb | button or link | TroubleshootDialog.svelte:185 |
| Share this project on a new Wi-Fi network |  | verb | button or link | WifiSyncSection.svelte:246 |
| Show |  | verb | label | EditorViewOptions.svelte:22 |
| Show all |  | verb | button or link | HiddenByFilter.svelte:20, SearchFilter.svelte:169 |
| Show all {0} |  | verb | button or link | DuplicateSetCard.svelte:123 |
| Show fewer examples |  | verb | button or link | PluginsView.svelte:363 |
| Show items below {0} |  | verb | button or link (screen reader) | tree-expander.svelte:22 |
| Show or hide captions |  | verb | button or link (screen reader) | PictureViewerDialog.svelte:144 |
| Show player |  | verb | menu item | audio-input.svelte:382 |
| Show selected |  | verb | button or link | ShowSelectedButton.svelte:28 |
| Show unchanged fields |  | verb | button or link | DiffCollapsed.svelte:27 |
| Show {0} more... | Show {0} more | verb, dots | button or link | EntryOrSensePicker.svelte:265 |
| Show {0} types |  | verb | button or link (screen reader) | ChangeTypeFilter.svelte:141 |
| Similar gloss |  | noun or phrase | label | DuplicateCheck.svelte:214 |
| Similar headword |  | noun or phrase | label | DuplicateCheck.svelte:212 |
| Similar meaning |  | noun or phrase | label | DuplicateCheck.svelte:214 |
| Similar word |  | noun or phrase | label | DuplicateCheck.svelte:212 |
| Simple |  | noun or phrase | tab | EntryListViewOptions.svelte:36 |
| Skip |  | verb | button or link | SubjectPopup.svelte:321 |
| Some of your last changes to "{0}" were not saved |  | noun or phrase | label | entry-autosave.svelte.ts:64 |
| Something went wrong |  | noun or phrase | dialog or page title | ViewErrorBoundary.svelte:42 |
| Sort language |  | noun or phrase | label | diff-fields.ts:86 |
| Sort rules |  | noun or phrase | label | diff-fields.ts:87 |
| Sort writing system |  | noun or phrase | button or link | SortWritingSystemMenu.svelte:27 |
| Start a conversation |  | verb | button or link | CommentPanel.svelte:239 |
| Start new |  | verb | button or link | NewEntryDialog.svelte:488 |
| Start recording |  | verb | label | recorder-trigger.svelte:95 |
| Starts with |  | noun or phrase | label | OpFilter.svelte:7 |
| Status |  | noun or phrase | label | diff-fields.ts:154 |
| Stop recording |  | verb | button or link (screen reader) | AddWordsView.svelte:165 |
| Stop recording |  | verb | label | recorder-trigger.svelte:95 |
| Stop sharing |  | verb | button or link | WifiSyncSection.svelte:198 |
| Submit |  | verb | button or link | EditPictureDialog.svelte:196 |
| Submit |  | verb | label | SubmitOrCancel.svelte:21 |
| Sync |  | verb | button or link | FwClassicSyncView.svelte:254 |
| Sync Changes | Sync changes | verb, capitals | dialog or page title | SyncDialog.svelte:105 |
| Sync Changes | Sync changes | verb, capitals | menu item | ProjectSidebar.svelte:184 |
| Sync FieldWorks Lite and FieldWorks Classic |  | verb | button or link | FwClassicSyncView.svelte:165 |
| Sync FieldWorks Lite and FieldWorks Classic in Lexbox |  | verb | button or link | SyncMethodList.svelte:105 |
| Sync failed |  | verb | button or link | SyncMethodList.svelte:83 |
| Sync now |  | verb | button or link | FwLiteSyncView.svelte:179, WifiSyncSection.svelte:228 |
| Sync now |  | verb | label | OpenFromFolderItem.svelte:62 |
| Sync with a USB drive or another folder |  | verb | button or link | SyncMethodList.svelte:115 |
| Sync with a folder... | Sync with a folder | verb, dots | button or link | FolderSyncSection.svelte:85 |
| Sync with another folder... | Sync with another folder | verb, dots | button or link | FolderSyncSection.svelte:76 |
| Sync with {0} |  | verb | button or link | FolderSyncSection.svelte:69, SyncMethodList.svelte:113 |
| Syncing... |  | running | button or link | FolderSyncSection.svelte:69, FwLiteSyncView.svelte:180 |
| System |  | noun or phrase | button or link | ThemePicker.svelte:110 |
| System |  | noun or phrase | label | utils.ts:80 |
| Tailor to this project |  | noun or phrase | label | NewPluginAiPanel.svelte:48 |
| Task view failed |  | noun or phrase | dialog or page title | TasksView.svelte:109 |
| Tasks |  | noun or phrase | menu item | ProjectSidebar.svelte:138 |
| Tell us about a bug or issue you’ve encountered. |  | noun or phrase | button or link | FeedbackDialog.svelte:44 |
| Tell us how you work and what would help most. Your ideas guide what we build. |  | noun or phrase | button or link | DashboardView.svelte:285 |
| This change |  | noun or phrase | tab | ActivityItem.svelte:181 |
| This folder doesn't exist. Check the path. Example: /media/yourname/USB |  | noun or phrase | label | FolderPicker.svelte:40 |
| This plugin can make changes without asking. Click to make it ask again. |  | noun or phrase | button or link | PluginRunView.svelte:159 |
| This word is done |  | noun or phrase | button or link | WordCard.svelte:37 |
| Toggle filters |  | verb | button or link (screen reader) | SearchFilter.svelte:136 |
| Toggle pinned |  | verb | label (screen reader) | EntryView.svelte:389 |
| Translate the Example sentence |  | noun or phrase, capitals | label | tasks-service.ts:286 |
| Translation |  | noun or phrase | label | plugin-api-adapter.ts:875, entity-config.ts:148 |
| Troubleshoot |  | noun or phrase | dialog or page title | TroubleshootDialog.svelte:141 |
| Troubleshoot |  | noun or phrase | menu item | HomeView.svelte:162, HomeView.svelte:207, ProjectSidebar.svelte:253 |
| Trusted |  | noun or phrase | button or link | PluginRunView.svelte:162 |
| Try again |  | verb | button or link | HomeView.svelte:236, RetryMessage.svelte:23, ViewErrorBoundary.svelte:46, DuplicatesView.svelte:201, WordCard.svelte:32 +4 |
| Try again |  | verb | label | PictureImage.svelte:75 |
| Try it |  | verb | button or link | PluginsView.svelte:348 |
| Try {0} |  | verb | button or link (screen reader) | PluginsView.svelte:345 |
| Turn analytics back on |  | verb | button or link | PrivacyDialog.svelte:50 |
| Turn on audio |  | verb | button or link | OfferAudioButton.svelte:69, OfferAudioDialog.svelte:149, TurnOnAudioButton.svelte:25 |
| Turn on audio for this project? |  | question | dialog or page title | OfferAudioDialog.svelte:101 |
| Type |  | verb | label | diff-fields.ts:82 |
| Type a Citation form |  | verb, capitals | label | tasks-service.ts:224 |
| Type a Definition |  | verb, capitals | label | tasks-service.ts:131 |
| Type a Gloss |  | verb, capitals | label | tasks-service.ts:115 |
| Type a Lexeme form |  | verb, capitals | label | tasks-service.ts:206 |
| Type a Lexeme form or Citation form |  | verb, capitals | label | tasks-service.ts:188 |
| Type a Word |  | verb, capitals | label | tasks-service.ts:206 |
| Type a word |  | verb | button or link | AddWordsView.svelte:150 |
| Type an Example sentence |  | verb, capitals | label | tasks-service.ts:257 |
| Type of variant |  | verb | menu item | VariantTypesMenu.svelte:21 |
| Unable to load picture |  | noun or phrase | label | PictureImage.svelte:87 |
| Undo |  | verb | button or link | DuplicatesView.svelte:229 |
| Undo |  | verb | label | OfferAudioButton.svelte:46, added-meanings.svelte.ts:123, merge-undo.svelte.ts:44, UnreadCommentBar.svelte:51 |
| Undo merge |  | verb | button or link | MergedEntryAlert.svelte:60, UndoMergeButton.svelte:44 |
| Undo this change |  | verb | button or link | HistoryView.svelte:176, RestoreVersion.svelte:120 |
| Undo this change? |  | question | dialog or page title | RestoreVersion.svelte:62 |
| Unknown |  | noun or phrase | label | utils.ts:79 |
| Unread |  | noun or phrase | label | CommentThread.svelte:113 |
| Unread |  | noun or phrase | label (screen reader) | CommentThread.svelte:112 |
| Unresolved |  | noun or phrase | label | DiffFieldRows.svelte:63 |
| Unsaved changes |  | noun or phrase | label | StudioHeader.svelte:21 |
| Untitled |  | noun or phrase | dialog or page title | EntryView.svelte:314 |
| Untitled |  | noun or phrase | label | DiffMultiSelect.svelte:46, DiffSelect.svelte:18, entry-autosave.svelte.ts:45 |
| Update {0} |  | verb | button or link | EditEntryDialog.svelte:161 |
| Update {0} |  | verb | dialog or page title | EditEntryDialog.svelte:131 |
| Updates |  | noun or phrase | dialog or page title | UpdateDialog.svelte:62 |
| Updates |  | noun or phrase | menu item | HomeView.svelte:151, ProjectSidebar.svelte:235 |
| Upload file |  | verb | button or link | SourcePanel.svelte:24 |
| Upload pending |  | verb | button or link | MediaManagerView.svelte:155 |
| Use |  | verb | button or link | ManageCustomViewsDialog.svelte:111 |
| Use this folder |  | verb | button or link | FolderPicker.svelte:63 |
| Use this version |  | verb | button or link | PasteBox.svelte:36 |
| Use {0} |  | verb | button or link | ManageCustomViewsDialog.svelte:107 |
| Use {0} |  | verb | button or link (screen reader) | ManageCustomViewsDialog.svelte:108 |
| Uses components as |  | noun or phrase | label | entity-config.ts:78 |
| Variant of |  | noun or phrase | label | entity-config.ts:86 |
| Variant of {0} |  | noun or phrase | label | VariantBadge.svelte:13 |
| Variants |  | noun or phrase | label | entity-config.ts:90 |
| Vernacular |  | noun or phrase | label | DiffFieldRows.svelte:61 |
| Vernacular writing systems |  | noun or phrase | label | diff-fields.ts:107 |
| Version |  | noun or phrase | label (screen reader) | StudioPreview.svelte:62 |
| View |  | verb | button or link | ViewPicker.svelte:45 |
| View Picture | View picture | verb, capitals | label | PictureImage.svelte:76 |
| View options |  | verb | button or link | ActivityViewPicker.svelte:12, EditorViewOptions.svelte:17, EntryListViewOptions.svelte:26 |
| View options |  | verb | button or link (screen reader) | EntryListViewOptions.svelte:26 |
| View the SIL privacy policy |  | verb | button or link | PrivacyDialog.svelte:56 |
| View {0} |  | verb | dialog or page title | EditEntryDialog.svelte:131 |
| What can a plugin do? |  | question | button or link | PluginsView.svelte:191 |
| What would you like to see here? |  | question | button or link | DashboardView.svelte:283 |
| Why is that? |  | question | button or link | FwClassicSyncView.svelte:228, FwClassicSyncView.svelte:274 |
| With comments |  | noun or phrase | label | CommentSelect.svelte:6 |
| With or without comments |  | noun or phrase | button or link | CommentSelect.svelte:28 |
| With unread comments |  | noun or phrase | label | CommentSelect.svelte:7 |
| With unresolved comments |  | noun or phrase | label | CommentSelect.svelte:8 |
| Word |  | noun or phrase | button or link | EntryOrSenseItemList.svelte:43, EntryOrSensePicker.svelte:335 |
| Word |  | noun or phrase | label | EditEntryDialog.svelte:29, plugin-api-adapter.ts:857, entity-config.ts:56, entity-config.ts:58, EntryMenu.svelte:52 |
| Word or Display as |  | noun or phrase, capitals | label | tasks-service.ts:178 |
| Word or meaning: |  | noun or phrase | button or link | EntryOrSensePicker.svelte:280 |
| Words and phrases |  | noun or phrase | label | morph-type-groups.ts:23 |
| Words you added |  | noun or phrase | label (screen reader) | AddWordsView.svelte:130 |
| Works on phones |  | noun or phrase | label | NewPluginAiPanel.svelte:49 |
| Writing System | Writing system | noun or phrase, capitals | button or link | WsSelect.svelte:19 |
| Writing Systems | Writing systems | noun or phrase, capitals | label | WsSelect.svelte:30 |
| Writing system code |  | noun or phrase | label | diff-fields.ts:81, diff-fields.ts:93 |
| Writing system: {0} |  | noun or phrase | label | editor-schema.ts:31 |
| Written |  | noun or phrase | label | TaskList.svelte:99 |
| Yes |  | noun or phrase | label | DiffFieldRows.svelte:59 |
| You appear to be offline. Can you connect to {0}? |  | question | button or link | LoginButton.svelte:42 |
| You're offline |  | noun or phrase | label | PictureImage.svelte:83 |
| Your dictionary starts here |  | noun or phrase | dialog or page title | DashboardView.svelte:171 |
| Your name |  | noun or phrase | dialog or page title | NameDialog.svelte:60 |
| Your name |  | noun or phrase | label (screen reader) | NameDialog.svelte:65 |
| Your name |  | noun or phrase | menu item | HomeView.svelte:147 |
| Your version, not added yet |  | noun or phrase | label | StudioHeader.svelte:19 |
| below {0} |  | noun or phrase | menu item (screen reader) | multi-select.svelte:481, select.svelte:341 |
| clear | Clear | noun or phrase | button or link (screen reader) | select.svelte:258 |
| custom field |  | noun or phrase | label | ChangeSummary.svelte:244 |
| {0} |  | name put in | label | HomeView.svelte:63 |
| {0} (FieldWorks Lite) |  | name put in, capitals | label | field-title.svelte:31 |
| {0} (FieldWorks) |  | name put in | label | field-title.svelte:32 |
| {0} Server | {0} server | name put in, capitals | label | Server.svelte:123 |
| {0} and subdomains |  | name put in | label | ActiveFilters.svelte:60 |
| {0} authors |  | name put in | button or link | ActivityFilter.svelte:106 |
| {0} is already on this device, so it was opened without syncing. |  | name put in | button or link | OpenFromFolderItem.svelte:61 |
| {0} of {1} done |  | name put in | label | SubjectPopup.svelte:252 |
| {0} replies |  | name put in | button or link | CommentThread.svelte:106 |
| {0} resolved |  | name put in | button or link | CommentPanel.svelte:277 |
| {0} was deleted |  | name put in | button or link | deleted-notice.ts:41 |

## State
PR 332 (draft, base claude/everything), head 057402db5. CI started by hand: run 52652047935.
Local Playwright needs tests/ui/local.playwright.config.ts (executablePath /opt/pw-browsers/chromium, not committed) and vite on 5491.
"plugin writes require user approval" is flaky on the base too (5 of 10).
Before merging: merge the base, pnpm run i18n:extract, eslint, docs screenshots.
