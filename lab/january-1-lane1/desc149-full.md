[Claude, autonomous] **Never merge this.** It holds everything from the long run in one place, to find what breaks when the branches meet.

### Run it with a separate data folder first

**Projects opened with any earlier build of this branch can't be used with this one. Make new test projects.** Since the second half of batch eighteen the model versions are: 3 rebuild (#257), 4 links, variants, merging and homograph numbers with reactions (#281 to #298, one version for all of them), 5 custom fields (#202, #314), 6 reversal entries (#219, #233), 7 the reviewed mark (#304), 8 subsenses (#308), 9 the default view (#333), 10 read-only fields (#340). **Since batch twenty-five also make new projects instead of those from batches twenty-three and twenty-four:** the stored names of a subsense's parent and of a removed reviewed mark changed. Older ones without either still open, but delete those that have custom fields of the type list or paragraph, because a device doesn't read their list again by itself (#314). Harmony refuses a version that changed after a project applied it, and the change types of the old merging are gone. FwHeadless refuses such a project. The app opens it, but only logs the error and skips the upgrade, so don't rely on what it shows. Projects from released versions and from `develop` do open: the sena-3 one from `develop` is upgraded and synced in a test.

A project opened here may not open in any other build afterwards. Point the app at an empty folder, and only use copies of projects.

```bash
# desktop app
FwLiteMaui__BaseDataDir=/path/to/empty-folder
# web version
LcmCrdt__ProjectPath=/path/to/empty-folder
# FieldWorks projects, for both: a folder with copies
FwDataBridge__ProjectsFolder=/path/to/copies
```

These are environment variables. Set them before starting the app.

### What is in it

| Pull request | Branch | At commit |
| --- | --- | --- |
| #111 | `claude/sense-pos-shared-msa` | cdf08810f |
| #117 | `claude/count-pos-edits-in-sync` | 14b9bbd26 |
| #118 | `claude/keep-children-on-list-delete` | 367dbd487 |
| #138 | `claude/no-sense-inside-itself` | 95c58c70c |
| #119 | `claude/skip-deleted-types-in-sync` | 5f29ba847 |
| #121 | `claude/stamp-only-synced-commits` | 04d2d0ec0 |
| #122 | `claude/fail-unsynced-download` | 8241009f3 |
| #130 | `claude/recover-stale-migration-lock` | 48008c473 |
| #131 | `claude/translation-ids-on-create` | a8c117060 |
| #147 | `claude/keep-replacement-pos-on-delete` | b81957cd4 |
| #153 | `claude/l10n-in-merges` | 728f77c37 |
| #155 | `claude/rich-text-object-ids` | 9fb465407 |
| #158 | `claude/allow-empty-names` | 319ac1661 |
| #148 | `claude/ime-in-empty-rich-text` | 492e42614 |
| #139 | `claude/steady-webkit-list-tests` | a87d1583e |
| #132 | `claude/sync-checks-1-replay` | 9fcca5d99 |
| #123 | `claude/projected-fks-no-action` | ed1f779e9 |
| #143 | `claude/restore-entry` | c62bd8bdb |
| #144 | `claude/restore-entry-screens` | ed916a9f4 |
| #134 | `claude/field-registry` | 9b265d90f |
| #135 | `claude/field-registry-views` | 1f4970d72 |
| #124 | `claude/search-1-text-folding` | d9dccca42 |
| #125 | `claude/search-2-extra-fields-backend` | d87cbd4bc |
| #126 | `claude/search-3-entry-list-controls` | 55e336338 |
| #127 | `claude/search-4-extra-fields-ui` | 75696ebed |
| #162 | `claude/list-state` | cfbc40865 |
| #133 | `claude/save-path` | e08745f4a |
| #167 | `claude/drafts-in-dialogs` | 6784a2c92 |
| #156 | `claude/sync-says-what-was-sent` | c10003326 |
| #157 | `claude/part-of-speech-edit` | a94b1df60 |
| #160 | `claude/send-live-updates` | 83038dc62 |
| none | `claude/fork-kind-workflow` | d72556786 |
| #141 | `claude/sync-checks-2-footprint` | f97e48bd7 |
| #150 | `claude/sync-checks-3-upgrade` | 73e53f390 |
| #164 | `claude/concurrent-fwdata-loads` | 149e53139 |
| #174 | `claude/semantic-domain-search` | 587622e23 |
| #179 | `claude/steady-join-session-test` | 54eea94b3 |
| #107 | `claude/peaceful-hofstadter-9d84e8` | 261aa3ca7 |
| #152 | `claude/save-before-send-receive` | 50586fc77 |
| #159 | `claude/atomic-sync-1-base-file` | 0bac63384 |
| #161 | `claude/atomic-sync-2-finish-saved-merge` | 0c59ee1d6 |
| #165 | `claude/keep-component-visibility` | d8949e35d |
| #166 | `claude/refresh-role-when-refused` | 0c1c900e7 |
| #170 | `claude/live-updates-reconnect` | 029415f46 |
| #171 | `claude/keep-msa-of-moved-sense` | 142f96ef8 |
| #172 | `claude/media-upload-result` | f6512939c |
| #173 | `claude/sync-dialog-without-server` | 9ab2242c6 |
| #175 | `claude/return-after-login` | 9afa73795 |
| #176 | `claude/paste-lines` | d6e2f50cb |
| #191 | `claude/letter-bar` | d97204553 (put onto the newer code by lane 2) |
| #181 | `claude/local-api-origins` | 0c7ee701d |
| #187 | `claude/open-never-creates-project` | 4cf86e600 |
| #183 | `claude/accessible-names` | 8a4f987c8 |
| #184 | `claude/accessible-page` | 538f587cc |
| #196 | `claude/fieldworks-fonts` | 11838382f |
| #190 | `claude/clearer-tasks` | 772b2fe00 |
| #185 | `claude/changed-by-others` | 0f20aa3ac |
| #186 | `claude/comments-mark-read` | 43e16de5e |
| #193 | `claude/morph-type-same-family` | 6cce0986a |
| #189 | `claude/subsenses-stay-on-move` | ffa50faab |
| #194 | `claude/link-display` | f07f91237 |
| #195 | `claude/link-display-variants` | 00105b1c5 |
| #151 | `claude/sync-checks-5-simulator` | 0c7a93cf9 |
| #178 | `claude/sync-checks-4-flex-judge` | 5ff069b18 |
| #192 | `claude/search-index-only-when-changed` | 546f7ed56 (put onto the newer code by lane 2) |
| #188 | `claude/harmony-fixes` | 7b97323eb |
| #180 | `claude/atomic-sync-3-merge-in-fork` | 4d2322862 |
| #198 | `claude/clearer-activity` | c25a99b25 |
| #199 | `claude/missed-events` | e7485006a |
| #200 | `claude/writing-system-retry` | 406d61307 |
| #201 | `claude/entry-of-object` | 39a2d6fda |
| #217 | `claude/long-texts` | a7850c600 |
| #207 | `claude/reset-keeps-fw-lite-words` | db0f0d2c9 |
| #204 | `claude/duplicates-button-webkit` | f8a126812 |
| #208 | `claude/viewer-small-fixes` | 86be9998a |
| #218 | `claude/home-screen` | 1bb83621d |
| #219 | `claude/reversal-1-read` | 8a21a6dda |
| #202 | `claude/custom-fields-1-storage` | 47bf9ad4d |
| #203 | `claude/custom-fields-2-fwdata` | 20c346432 |
| #214 | `claude/refuse-older-backup` | 3384bd67e |
| #220 | `claude/paratext-sign-in-state` | cb766612e |
| #221 | `claude/dialog-corners` | 19d0d5294 |
| #223 | `claude/remove-stray-flex-settings` | 7c4598b60 |
| #243 | `claude/moved-sense-keeps-form` | 8d253aad4 |
| #244 | `claude/read-changes-of-newer-apps` | 7a869272a |
| #225 | `claude/small-viewer-faults` | 0f3276227 |
| #226 | `claude/renumbered-word` | 7d05b4476 |
| #231 | `claude/restore-in-history` | a4010ec2f |
| #232 | `claude/exact-time-tap` | 390f79411 |
| #227 | `claude/api-lexicon-kind` | 4b614297b |
| #228 | `claude/api-errors` | 61ba72f19 |
| #229 | `claude/api-data-folder` | 0f4acc55a |
| #230 | `claude/api-affix-markers` | 5cd97385c |
| #238 | `claude/replace-one-picture` | 7a45d15d4 |
| #239 | `claude/fast-part-of-speech-filter` | 979ef15b8 |
| #245 | `claude/sense-move-same-key` | 8180ced27 |
| #233 | `claude/reversal-2-sync` | 073a48b3e |
| #222 | `claude/custom-fields-3-sync` | 36e0a9df1 |
| #303 | `claude/custom-fields-4-screens` | 01efecdf8 |
| #305 | `claude/recorded-word-names` | 249858f7f |
| #306 | `claude/recorded-meaning-no-address` | ac25e7120 |
| #316 | `claude/lab-add-words-on-everything` | 2dbd0ed81 |
| #242 | `claude/keep-unsent-recordings` | f119a126e |
| #240 | `claude/keep-unsaved-recording` | 3377b6c10 |
| #247 | `claude/no-empty-meaning-dialog` | a2728fcce |
| #248 | `claude/first-playback` | 5aa721f77 |
| #251 | `claude/audio-in-fields` | 22cbb58b8 |
| #197 | `claude/turn-on-audio` | 0142fd049 |
| #254 | `claude/audio-is-there` | 82605d111 |
| #235 | `claude/ordered-lists` | 1eee309b2 |
| #236 | `claude/stop-old-clients-retrying` | 6fec4390e |
| #237 | `claude/ci-playwright-install` | 741f2db44 |
| #257 | `claude/rebuild-first` | 5ab7cf90a (the code is here as 8f60fc5d7) |
| #258 | `claude/interrupted-send-receive` | bed13833e (put onto the newer code by lane 2) |
| #259 | `claude/lexeme-form-stamp` | ccb5fae15 |
| #260 | `claude/unique-sort-positions` | 898f731aa |
| #261 | `claude/semantic-domain-tree` | bae0b7de6 |
| #262 | `claude/copied-media-size` | f0b4aafa3 |
| #263 | `claude/renamed-list-items` | c9f418376 |
| #264 | `claude/sync-mutation-tests` | c97861bb5 |
| #265 | `claude/new-media-own-name` | b6937727f |
| #266 | `claude/commits-sync-index` | c04230c84 |
| #267 | `claude/keep-unreadable-changes` | 9458a98b7 |
| #269 | `claude/links-to-unread-senses` | fd68cbde0 |
| #270 | `claude/activity-author-names` | b5d497ef0 |
| #271 | `claude/rebuilds-one-by-one` | 6e4c8b4da |
| #272 | `claude/lexeme-form-swap` | 7b8ad04f3 |
| #274 | `claude/picker-filter-while-loading` | d49a1e7a3 |
| #275 | `claude/what-fieldworks-lacks` | acb6b320f |
| #276 | `claude/media-over-wifi` | 94339166b |
| #277 | `claude/edit-keeps-its-start` | 58468d2be |
| #278 | `claude/no-autocorrect-in-vernacular` | d8069a1e2 |
| #279 | `claude/dialog-keeps-focus` | 857822453 |
| #282 | `claude/faster-search-table` | 263023afc |
| #287 | `claude/senses-without-pos-get-msa` | d7b685639 |
| #289 | `claude/inserted-component-like-flex` | 445dd1858 |
| #290 | `claude/first-component-like-flex` | 832375e6d |
| #291 | `claude/unknown-morph-type-like-flex` | dc3dd217b |
| #292 | `claude/derivation-step-like-flex` | 9224b9e44 |
| #294 | `claude/infix-position-like-flex` | b6c99ccfe |
| #295 | `claude/same-edit-every-write` | 50053b225 |
| #281 | `claude/dynamic-changes` | a8e631120 |
| #283 | `claude/links-dynamic` | a521afd35 |
| #284 | `claude/variants-dynamic` | 259cbca5f |
| #285 | `claude/variants-dynamic-screens` | 9fd63b0b4 |
| #288 | `claude/merge-dynamic` | ae19f62b9 (the code is here as eb6d0882a) |
| #293 | `claude/homograph-dynamic` | 3766d9e46 |
| #298 | `claude/merge-dynamic-screens` | cc3baac2b (only #288's new commit) |
| #299 | `claude/missing-references` | 1d17de19b |
| #300 | `claude/too-large-upload-answer` | 58672502d |
| #296 | `claude/refuse-reused-ids` | 671a85670 |
| #297 | `claude/writing-system-in-both-lists` | 589473ee6 |
| none | `claude/same-edit-every-write` (compares every edit with FLEx's own code) | 50053b225 |
| none | `claude/sync-mutation-tests-2` | a05bb7f70 |
| none | `claude/e2e-download-again` | 90991ccdf |
| #301 | `claude/sort-by-gloss` | d063bd1ec |
| #302 | `claude/restore-version` | 891b7e5fc |
| #304 | `claude/reviewed-mark` | eda7bb095 |
| #309 | `claude/reviewed-mark-screens` | d0ff402d8 |
| none | `claude/lab-reviewed-on-everything` (how #304 and #309 fit the rest) | a0a90468d |
| #314 | `claude/custom-field-targets` | 4e46a69a0 |
| #310 | `claude/reversal-3-screen` | 1a146cf96 |
| #308 | `claude/subsenses-read-only` | 17b276449 |
| #320 | `claude/live-update-older-change` | c8bf5691d |
| #328 | `claude/allomorphs-show` | 90e5503f1 |
| #329 | `claude/allomorphs-add` | a8d75fc28 |
| #323 | `claude/device-language` | ebd4e46be |
| #327 | `claude/whats-new` | 46adb2629 |
| #319 | `claude/merge-dynamic-keeps-text-analyses` | bc4c3c011 |
| #321 | `claude/custom-field-search` | 94abe48a2 |
| #331 | `claude/start-without-fieldworks` | 6d3959d21 (the test is here as d1a0a5fc4) |
| #336 | `claude/plugin-write-approval` | 735eb0b4d |
| #311 | `claude/return-after-registering` | 59430506e |
| #312 | `claude/return-from-confirmation-mail` | 6acde955d |
| #315 | `claude/lab-sharing-links-server` | 7e1a40dbc |
| #317 | `claude/lab-sharing-links-pages` | 58b69c53a |
| #332 | `claude/button-labels` | 2225f45b2 |
| #324 | `claude/unreadable-fwdata` | bf5413d8f (put onto the newer code by lane 2) |
| #325 | `claude/restore-custom-fields` | adeac1156 |
| #326 | `claude/long-word-preview` | 91c910d85 |
| #322 | `claude/comments-panel-narrow` | 10dea526b |
| #342 | `claude/merge-with-deleted-list-item` | 6413e7448 |
| #333 | `claude/default-view` | 7f32f86f0 |
| #334 | `claude/default-view-screens` | 2fff04643 |
| #337 | `claude/circumfix-parts-like-flex` | 1f87a6f90 |
| #338 | `claude/link-names-other-language` | 366eba3fb |
| #340 | `claude/view-read-only` | 9d18279b1 |
| #341 | `claude/view-read-only-screens` | 9bf0707dd |
| #343 | `claude/special-letters` | 58d34e712 |
| #345 | `claude/undo-in-rich-text` | b4b37ccbd |
| #346 | `claude/first-start` | d7c421d5c |
| #347 | `claude/focus-after-delete` | 9e8829479 |
| #348 | `claude/lost-access-notice` | 41e7a9e1b |
| #350 | `claude/typed-field-above-button` | f86168303 |
| #351 | `claude/keyboard-only` | 4b04a7ee1 |
| #352 | `claude/keyboard-word-list` | e826c904c |
| #353 | `claude/open-faster` | dc3afba6e |
| #354 | `claude/comment-on-meaning` | 095fdeb83 |
| #355 | `claude/add-words-two-windows` | 45ce16347 |
| #356 | `claude/save-word-at-once` | e2e42c6b1 |
| #357 | `claude/say-merge-refused` | 8a4c2328b |
| #358 | `claude/view-form-keeps-changes` | 3dc5a98be |
| #359 | `claude/bold-keeps-sidebar` | 48a721adb |
| #360 | `claude/notification-beside-menu` | e82e1ffdd |
| #361 | `claude/word-shown-as` | 9f43aab7c |
| #362 | `claude/faster-link-lookups` | c01817a14 |
| #363 | `claude/faster-review-list` | 26567730e |
| #364 | `claude/late-popstate` | 0a16de2bd |
| #368 | `claude/task-shows-word` | 662712024 |
| #369 | `claude/moved-translation` | 2a6e82aea |
| #370 | `claude/first-stays-first` | 172454504 |
| #371 | `claude/moved-into-deleted` | a26c108e1 |
| #377 | `claude/text-direction` | 8f9cdacbe |
| #379 | `claude/photo-and-sound-in-list` (cherry-picked in `claude/lab-lost-people`) | bebb7e79c (put onto the newer code by lane 2) |
| #380 | `claude/history-of-meanings` (cherry-picked in `claude/lab-lost-people`) | 15b9ed395 |
| #381 | `claude/lite-words-on-dashboard` | b895921ef |
| #382 | `claude/add-meaning-in-page` | f720ddba7 |
| #383 | `claude/room-between-items` | 2c7ce22a8 |
| #349 | `claude/collect-from-word-list` (was in batch twenty-six, but not in the table) | 9243b86a5 |
| #372 | `claude/project-link-opens-app` | ab3b72a42 |
| #378 | `claude/project-link-mails` | 92faa6771 |
| #384 | `claude/small-faults-of-tryout` | 0bad509c4 |
| #385 | `claude/moved-into-deleted-late` | 1b1a1116a (the tests are here as 343d1ad92, 830b32f45 and 638db116b) |
| #386 | `claude/demo-answers-like-backend` | 9d300e96f |
| #387 | `claude/fewer-tabs-new-word` | f23c5efd0 |
| #388 | `claude/merge-message-and-forms` | 77d497440 |
| #389 | `claude/merges-for-older-apps` (5cb28db29 of it) | e92b4ee9a (newer commits of #288) |
| none | `claude/lab-batch27-lane2` (#372, #378, #384, #386, the docs, and the newest #198, #298, #309, #349) | 6fdf4b1a1 |
| none | `claude/lab-batch27-lane3` (#385, #387, #388) | 40ef5907b |
| none | `claude/lab-late-on-batch26` (#385 where a merge counts as a delete, and both sides on one word with media) | 14da085f1 |
| none | `claude/lab-replays` (100 more replays) | d52418707 |
| none | `claude/lab-merges-for-older-apps` (#389 here) | f430c7bcb |
| none | `claude/lab-batch27` | 0937bfb64 |
| #366 | `claude/right-to-left-text` | 8c4773957 |
| #373 | `claude/add-words-late-answers` (what it says is here through the lab branches; its own commits aren't, because it is cut to one page) | 785c3e913 |
| #390 | `claude/typed-while-word-is-saved` | 400784583 |
| none | `claude/lab-batch28-parts` (the readers' and testers' fixes: #143, #260, #366, #370, #380) | d15ca4fa9 |
| none | `claude/lab-webkit27` (three tests that were red in WebKit) | 5848c0b1a |
| none | `claude/lab-ci-split` (a job for the tests of the sync) | e4f17ade0 |
| none | `claude/lab-tryout-27` (try-out with whole tasks, #133, #167, #185) | 05948edfb |
| none | `claude/lab-finds27` (#167, #185, #316, #349, #355, #384) | dcad6dd8f |
| none | `claude/lab-batch28-lane3` (#180, #390, #392) | 7d7132ba7 |
| none | `claude/lab-reader-tryout27` (#167, #251, #373) | 409788780 |
| none | `claude/lab-reader-order` (where an added or moved item lands: #260, #370) | 1c5fd2c8e |
| none | `claude/lab-batch28` | 61408af01 |
| #365, #373, #374, #375 | `claude/word-list-only` (recorded as merged at this commit without file changes: the code is here through the lab branches, and these are cut to one page) | #365 8b80e4d0f, #373 79d20d9f2, #374 2989a0c09, #375 a970657ea |
| #391 | `claude/keep-typed-texts-in-merges` | c94957e68 (newer commits of #288) |
| #392 | `claude/typed-while-meaning-is-added` (with the merge screens) | dd140411a |
| #393 | `claude/hold-opens-only-the-menu` | 4ac276ea7 |
| #394 | `claude/user-guide-link` | 5cd73c3b3 |
| #395 | `claude/topics-in-preview` | 816ad3c4f |
| #396 | `claude/larger-system-text` | bd948c768 |
| #399 | `claude/save-names-its-start` | 51cf68f07 |
| #400 | `claude/keep-typed-when-turned` | a97e3cb5b |
| none | `claude/lab-reader-addwords` (#399 and what uses it) | de8f150ff |
| none | `claude/lab-reader399` (second reader of #399) | 55aec3b6c |
| none | `claude/lab-batch28-lane2` (#391, CI jobs) | a585ab039 |
| none | `claude/lab-readsteps` (#393 to #396) | ccfceff68 |
| none | `claude/lab-batch29-lane3` (#390, #392, #400) | 041890589 |
| none | `claude/lab-late-on-batch28` (#385) | 2417e0b82 |
| none | `claude/lab-batch29` | cf71a9d75 |
| none | `claude/lab-reader29` (four faults that the reader of batches 28 and 29 found: #399, #395) | efc5a42f0 |
| #397 | `claude/filter-by-more-fields` | 8d61449ea |
| #398 | `claude/search-notes` | 7b6906b93 |
| #401 | `claude/list-closed-before-found` | 1b221702e |
| #402 | `claude/demo-pictures` (in batch twenty-nine already, without a row) | d00e4390b |
| none | `claude/lab-reader29` (second reader of batch twenty-nine) | efc5a42f0 |
| none | `claude/lab-batch29-lane3` (#298, #390, #392, #400) | c72c83f3c |
| none | `claude/lab-batch30-lane2` (search and filters, #401, #402) | d1939d589 |
| none | `claude/lab-replays-2` (120 more replays) | 79994defc |
| none | `claude/lab-batch30` | 8f2940bd3 |
| none | `claude/lab-harden399` (required condition, shared cases, unsaved work by user) | ba5eb6f71 |
| none | `claude/lab-reader30` (reader of batch thirty) | 101c25566 |
| none | `claude/lab-reader30-lane2` (reader of lane 2's part) | 64b73f4ad |
| none | `claude/lab-shipped-setting` (merges not repeated, #143) | c93dded4a |
| none | `claude/lab-reader143b` (#143 at c62bd8bdb: restored words that need nothing are left alone) | 2047cde6d |
| none | `claude/lab-batch31` | 901072ea1 |
| #403 | `claude/recording-dialog-read-only-look` | 007b20e9b |
| #404 | `claude/activity-pictures-by-name` | 57ca5c761 |
| #405 | `claude/faker-mixes-up-types` | b33d0b869 |
| #406 | `claude/restore-meaning` | 1effa6c04 |
| #408 | `claude/fwdata-one-edit-at-a-time` | 486e18f5a |
| #409 | `claude/fwdata-read-between-edits` | 1ab942e60 |
| #410 | `claude/local-api-save-before-answer` | 36c12909e |
| #413 | `claude/activity-names-in-project-order` | 7c7217215 |
| #414 | `claude/media-not-arrived-yet` | 49f4bfee8 |
| none | `claude/lab-reader31` (reader of batch thirty-one) | 73a5d4336 |
| none | `claude/lab-batch31-lane3` (lane 3: both sides on one word) | a81952959 |
| none | `claude/lab-batch32-lane3` (lane 3: one edit at a time in FieldWorks projects) | 83056e329 |
| none | `claude/lab-batch32-lane2` (lane 2: restoring meanings, Activity, pictures) | 03bd5803e |
| none | `claude/lab-reader32-lane2` (reader of lane 2's part) | f51d7bef5 |
| none | `claude/lab-open-word-31` (saves in the open word show what they replaced) | d8caf3615 |
| none | `claude/lab-reader-open-word` (its reader) | ca354bc49 |
| none | `claude/lab-reader32` (fresh reader of batch thirty-two) | 693b35c4e |
| none | `claude/lab-small-screens-31` (three small faults of screens) | 1ecac3a49 |
| none | `claude/lab-note-webkit` (the note with a replaced text stays) | 5ee8ae673 |
| none | `claude/lab-batch32` | 7c8ef3323 |
| #407 | `claude/late-edits-of-merged` | 739a27056 (only #288's new commit) |
| #412 | `claude/screen-reader-names` | 7f59647fc |
| #415 | `claude/media-still-in-use` | 5ee8b5446 |
| #416 | `claude/search-allomorphs` | d7e75b509 |
| #417 | `claude/merged-text-after-reload` | 9b7d06aee (its changes, put onto the newer code for saving here) |
| none | `claude/lab-design32-fixes` (what a design review of batch thirty-two found) | aed59e5e8 |
| none | `claude/lab-batch33-lane2` (lane 2: late text in a merged word, screen readers) | 8966b5c2e |
| none | `claude/lab-batch33-lane3` (lane 3: files in use, allomorphs, merged text after a reload) | 6af4724f1 |
| none | `claude/lab-batch33` | 0c1b4beaa |
| #419 | `claude/cleared-after-leaving` | c576d49a7 |
| #420 | `claude/default-font-in-file` | f736ee63d |
| #418 | `claude/list-draws-its-buffer` | cf751b56d |
| #318 | `claude/merge-keeps-text-analyses` | 74db1f014 |
| none | `claude/lab-replays-3` (the judge of the replays, and the first 272 again) | 744b8495a |
| none | `claude/lab-reader33-lane2` (lane 2: a reader of batch thirty-three) | 3b6c6de5e |
| none | `claude/lab-docs-on-batch33` (the user guide matched to the app) | a60bcc4da |
| none | `claude/lab-whole-project-check` (edits in a whole project with hidden data) | faa45e4d9 |
| none | `claude/lab-whole-project-restored-links` (the same for restored meanings) | 5f1794014 |
| none | `claude/lab-unexplained-2` (#288 with #319) | d9c7634d4 |
| none | `claude/lab-mixed-builds-32` (released, middle and new builds beside each other) | 2af781456 |
| none | `claude/lab-batch33b-lane2` (lane 2, final) | befd05d76 |
| none | `claude/lab-tryout34` (a task says that a word was merged, not deleted; clash of #399 and #298, 497396c36) | 208e280ea |
| none | `claude/lab-whole-project-with-fonts` (not in: the whole-project check with its newest expectation, which befd05d76 takes out) | e026c3236 |
| none | `claude/lab-batch34` | 63ee5914a |
| #421 | `claude/page-memory` | 1a1a62b3a |
| #422 | `claude/diff-by-words` | 80f3b3474 |
| none | `claude/lab-small-screens-34` (small screens and keyboards) | aa26c7fd7 |
| none | `claude/lab-reader35-lane2` (lane 2: a reader of batch thirty-four, with claude/lab-reader34-lane2 and claude/lab-memory) | 87def3f4e |
| none | `claude/lab-batch35` | 3ef316763 |
| #425 | `claude/folder-download-faster` (the code is here as e5f4682dd and f8850c03f) | 01c454b6f |
| #426 | `claude/same-order-everywhere` (the code is here as 2824f0e26, with the parts of #202 and #284) | 3754ef475 |
| #427 | `claude/drafts-survive-kill` (the code is here through `claude/lab-durable-drafts`, eb2506635) | fa92180ed (put onto the newer code by lane 2) |
| none | `claude/lab-addwords-design` (the page for adding words, compared with a design made before reading it) | 496012377 |
| none | `claude/lab-small36` (tasks and letters on a phone, and a change of user on the open page) | dc16608e4 |
| none | `claude/lab-durable-drafts` (drafts that survive a killed app) | eb2506635 |
| none | `claude/lab-open-faults` (lane 2: faults that nobody had picked up; without 46aa4e08c) | a1bfbc4c4 |
| none | `claude/lab-bigproject` (faults found with a big project) | 51797611e |
| none | `claude/lab-batch36` | 51797611e |
| #428 | `claude/logs-without-texts` (the code is here as 9b321dcbb and ca05cb037) | 220b5aa2e |
| #429 | `claude/new-translation-in-activity` (the code is here as cde8fd996) | fcd8dfdda |
| #430 | `claude/large-dictionary-speed` (the code is here as 78ab689e5, 3970ecb84 and 89d14e9fb) | e56f1d946 |
| #431 | `claude/hidden-writing-systems` (the code is here as 3b5b00a37 and older commits) | 0b7f67be2 |
| #432 | `claude/messages-beside-buttons` (the code is here as c6d6d7644 and a3a6ca9bc, in a form for the screens here) | befb9c6ad |
| none | `claude/lab-merge-records-seen` (lane 2: a merge records what its author had seen) | a1fcb6282 |
| none | `claude/lab-large-dictionary` (lane 2: speed with 40,000 words) | 02d52dd1c |
| none | `claude/lab-texts-36` (lane 2: corrections of the texts) | c99882f93 |
| none | `claude/lab-hour-41` (lane 2: an hour of work on two devices) | 87fedcce2 |
| none | `claude/lab-reader40-lane2` (lane 2: a reader of the speed, and repeats in merges) | 44144a396 |
| none | `claude/lab-reader42-lane2` (lane 2: a reader of what a merge stores) | 87460a7b6 |
| none | `claude/lab-guard43` (lane 2: messages beside the buttons, and a constant for late edits) | ffde53f9c |
| none | `claude/lab-batch36-lane2` (batch thirty-seven) | 192651811 |
| none | `claude/lab-guards37` (tests that notice what nobody thought of, and the long tests on request) | a49b01e95 |
| none | `claude/lab-batch38` (batch thirty-eight) | 9b1c1a336 |
| none | `claude/lab-batch39` (this state, batch thirty-nine) | 4f4160096 |
| none | `claude/lab-batch26-lane2` (lane 2 and 3 of this batch, with `claude/lab-batch26-lane3` 2d912b84a) | 472efdadd |
| none | `claude/lab-reader25` (the second read of batch 25) | 6e8e2cf96 |
| none | `claude/lab-ci25` (what CI found in batch 25) | 8fd9eb162 |
| none | `claude/lab-restore-late-on-everything` (#143 and what is on it) | d95a1b961 |
| none | `claude/lab-tryout-25` (#377 and the scripts of the try-out) | ea6beafd5 |
| none | `claude/lab-old-rewrites` (the newest #293 here, and what older builds keep of each change) | 58d406f79 |
| none | `claude/lab-lost-people` (#379 to #382 and the newest #303, #329, #341) | 4fa5bd68d |
| none | `claude/lab-lost-text` (#383, and a restored version that takes out a custom text) | 2247bc97b |
| none | `claude/lab-reader-three` (the second read of #293, #308 and #383) | 460080e22 |
| none | `claude/lab-batch26` (batch twenty-six) | 0f5bfe3a7 |
| none | `claude/lab-batch25-lane1` (#308, #143, #347 and the tries of batches 22 and 23) | c9e818f1a |
| none | `claude/lab-batch25-lane3` (how the views, letters and keyboard fit the rest) | 1633a7d6a |
| none | `claude/lab-lost-access-on-everything` (#348) | 09c6bd833 |
| none | `claude/lab-comment-on-meaning-on-everything` (#354) | 8e525fb2c |
| none | `claude/lab-small-faults` (small faults of the combined branch) | 56de90895 |
| none | `claude/lab-formats-2` (final formats, with the audit of all stored formats) | 498dd7c28 |
| none | `claude/fix-merged-subsense-place` (part of #288 now) | 607e30688 |
| none | `claude/lab-tryout-23` | e33a13c42 |
| none | `claude/lab-batch25` (batch twenty-five) | 5f0d5495a |
| #344 | `claude/pods-migrate-one-at-a-time` | 237a16dae |
| none | `claude/lab-batch24-lane2` (how these fit the rest) | 6ea9c3694 |
| none | `claude/lab-batch24-lane3` | 7e1615464 |
| none | `claude/lab-restore-reversal-on-everything` (#233 with restoring) | 4ea776e9a |
| none | `claude/lab-reader24` (second reader: fixes and tests) | 97ffb7fe9 |
| none | `claude/lab-batch24-final` (batch twenty-four) | ed81b7891 |
| none | `claude/lab-tryout-22` (a tester's data fixes with the merging branches below) | f57601ae0 |
| none | `claude/lab-cf-loss` | 7d5e011db |
| none | E2E tests with two devices, taken over as one commit from `claude/lab-two-devices-e2e` | at fde561459 |
| Harmony fork PR 2 | `claude/resend-same-millisecond-commits` | a2495348b |
| Harmony fork PR 3 | `claude/stamp-commits-after-stored-history` | af86be32e |
| Harmony fork PR 4 | `claude/reproject-rewound-entities` | 7c5c3b0c7 |
| Harmony fork PR 6 | `claude/upload-every-pending-resource` | 3ca0f8a26 |
| Harmony fork PR 7 | `claude/commit-times-in-microseconds` | ff1c24a96 |
| Harmony fork PR 8 | `claude/swap-unique-values` | 261dcac38 |
| Harmony fork PR 9 | `claude/expose-missing-commit-count` | 804c86c05 |
| Harmony fork PR 10 | `claude/stray-sync-files` | f7bce2ef6 |
| Harmony fork PR 11 | `claude/name-failed-change` | 49918838d |
| Harmony fork PR 12 | `claude/test-bulk-write-and-dump` | 322dcb697 |
| Harmony fork PR 13 | `claude/read-changes-in-any-case` | c9671ea61 |
| Harmony fork PR 14 | `claude/bounded-rebuild` | d5ff1be8c |
| Harmony fork PR 15 | `claude/empty-unknown-tables` | a2748b96d |
| Harmony fork PR 16 | `claude/keep-unreadable-changes` | f2320ebda |
| Harmony fork PR 17 | `claude/dynamic-changes` | 1e8026e11 |
| Harmony fork PR 18 | `claude/reaction-knows-its-author` | 8027285ce |
| Harmony fork PR 19 | `claude/lookup-by-key` | 8c45d4ca3 |

`backend/harmony` is these seventeen Harmony branches merged into the fork's `main`, except that one test class of PR 12 has another name (see the tenth batch). Its 792 tests pass, without the performance ones.

### Not in it yet

| Pull request | Why |
| --- | --- |
| #154, #168, #177, #224, #255, #256, #268, #273, #280 | Replaced by #283 (links), #284 and #285 (variants), #288 (merging) and #298 (its screens). Their commits are in the history of this branch, their code isn't any more |
| #96 | Replaced by #296 |
| #17 | Waits for a decision: it can still undo someone's offline move of a neighbouring item. #260, the part that needs none, is in |
| #108, #109, #110, #112 | Left out on purpose |
| #69 | Replaced by #173, except for its "Try again" and the link for unknown servers |
| #182 | Replaced by #186. Its question for a name before the example project is made is left out |

### Fixed here because branches clash

**Where a row names #154, #168, #177, #224, #255, #256, #268, #273 or #280, read the pull request that replaced it** (see above). The solution still holds, unless the second half of batch eighteen says something else.

- Harmony PR 2 changes which commits are resent. The server's count of missing commits has to follow the same rule (`CrdtCommitService`).
- #123 and #125 both add a migration. The search one is recreated after the foreign key one, as `20261223221828_AddExamplesToEntrySearchTable`, with its SQL copied by hand. The steps are in #125.
- The merge of #125 dropped a using line in `EntrySearchServiceTests` without a conflict. It is back.
- #123's test of an interrupted migration ran every later migration too. It now runs only its own.
- #127 and #144 both add texts to the translation files. Both sides are kept.

**Added in the batch of December 24.** What the second one must change once the first is merged:

| Pair | Change |
| --- | --- |
| #117 and #147 | #117's test `DeletingUsedPartOfSpeechInCrdt_CountsOneFwDataChange` expects 0 CRDT changes, not 2 |
| #143 and #156 | #143's test in `EntryRestoreTests` uses `GetUnsyncedCommits`; #156 removes `GetUnsyncedCommitIds` |
| Harmony PR 2 and 3, and #156 | An edit made after a clock ran ahead is sent at once. #156's test for the skipped edit becomes `AnEditMadeAfterTheClockRanAhead_IsSentAtOnce` |
| #158 and #162 | `list-query.ts` uses `semanticDomainFilterClause`, so a domain without a code can be filtered |
| #144 and #162 | A deleted word that the URL asks for stays selected (`BrowseView.svelte`). Otherwise Back or a link no longer offers to restore it |
| #133 and #144 | `EntryView.svelte` needs the `Alert` import, and `restore()` uses `shownSnapshot`. The merge shows no conflict |
| #133 and #144 | `restore()` calls `dismissNotSaved`, so a message about text that Restore saved is closed. The merge shows no conflict |
| #107 and #156 | The sync dialog says "sent", not "uploaded". No conflict shown |
| #133 and #148 | Both change how `lcm-rich-text-editor.svelte` takes over a new value. Keep both checks |
| #138 and #154 | Same lookup in `CreateComplexFormComponent`. The code is equal; keep #138's comment |
| #157 and #127 | `EntryRow.svelte` uses `getCurrentLabel` inside #127's new layout |
| #162 and #167 | Both keep unsent comments. #167's way stays; its description lists what to drop from #162 |
| #135 and #167 | An unfinished word keeps the view it was typed in (`view` in the draft), and the focus goes to the first field that shows |
| #132 and most sync fixes | `ReplayKnownFailures.cs` changes with #111, #117, #138, #147, #157 and #158. The version here fits all of them |

**Added in the second batch of December 24:**

| Pair | Change |
| --- | --- |
| #121 and #156 | Keep #156's marking of sent commits. #121's `SyncRepository.SyncWithServer` isn't needed: `SyncServiceTests` runs the real sync, with a test for each of its scenarios |
| #154 and #165 | In `InsertComplexFormComponent`, ask `ThrowIfFieldWorksRefuses` before `MoveComponent` as well |
| #156 and #107 | The FieldWorks Classic view counts with #156's `countUnsentChanges`, which works offline and counts files too. The dialog also counts again after a failed sync |
| #156 and #172 | Both change `LcmMediaService` at the same place. Keep `CountPendingUploads` and the new return type |
| #156 and #173 | `openDialog` in `sync-dialog.test.ts` takes its options by name. The guide lists both new messages |
| #157 and #174 | `SenseEditorPrimitive.svelte` no longer needs `usePartsOfSpeech`; `select.svelte` needs both new imports |
| #158 and #174 | `useSemanticDomainSearch` uses `semanticDomainLabel`, so a domain without a code or name is shown as elsewhere |
| #141 and #111 | The text analyses of a sense follow it to its new grammatical info. The footprint test expects that. No conflict shown |
| #141 and #157 | A part of speech made in FW Lite gets its name as abbreviation. The footprint test expects that. No conflict shown |
| #141 and #154 | `ComponentLinkedToASenseOfAnotherEntry_AddedInFwLite` can't be made any more. It is now `ComponentSense_MovedToAnotherEntryInFwLite`, which found that only the second sync repairs the link of a sense that moved in FW Lite: a new known failure. No conflict shown |
| #141 and #165 | A removed component also leaves the list of places where FieldWorks shows the complex form. `ScenarioRunner` allows exactly that. With two references, a new component now goes to one of them only, but not to the one FieldWorks would take: still listed as a known failure. No conflict shown |
| #150 and #130 | Looking for the lock of a killed migration opens an old database four times more, so the known error in the log is listed 9 and 18 times in `UpgradeKnownFailures.cs`. No conflict shown |
| #141 and #111, #117, #131, #147, #154, #155, #158, #165 | Their entries leave `FootprintKnownFailures.cs` |
| Most viewer branches | The translation files: keep both sides, then run `pnpm i18n:extract` |

**Added in the third batch of December 24 (variants and the letter bar):**

| Pair | Change |
| --- | --- |
| Harmony PR 8 and #168 | #168 carries the same change as two cherry-picked commits. The merge leaves one copy. Drop them from #168 once Harmony PR 8 is released |
| Harmony PR 4 and 8 | Both change `FastProjection`. The rows that PR 4 projects again go through the same step that frees unique values. No conflict shown |
| #168 and #123, #125 | `AddVariants` keeps its id and comes last. Only `LastMigrationId` conflicts in the model snapshot. Model version 4 is still free |
| #168 and #165 | Keep #165's `MoveComponent` beside #168's `SkipRefusedLink` |
| #168 and #138 | Moving a sense to the end: use #168's `AddOrMoveToEnd` |
| #168 and #118 | `DeleteSense` first moves the subsenses up, then calls `DeleteWithEmptiedVariantRefs` |
| #168 and #119 | `SyncInternal` first calls `RemoveDeletedReferences` on the CRDT entries, then filters their variant types |
| #168 and #143 | `EntryRestoreService` brings the variant links back too, in both directions, with their types, comment and flag. What can't come back is named (`VariantOf`, `Variant` in `LeftOutPartKind`), and `EntryRestoreTests` and `RestoreEntrySyncTests` cover it. **No conflict shown: `EveryObjectTypeIsConsidered` fails without it.** Known limit: an edit of a link that was made before the restore, but arrives after it, is lost |
| #168 and #143 | The FAQ no longer lists variants as lost by a restore |
| #168 and #132, #141, #150 | The sync checks now judge variants: `FwLiteSupport`, `SnapshotComparison`, `FwLiteChanges` and `FullEntry` know them, and `ScenarioRunner` allows a reference that appears or goes with a link. No conflict shown |
| #168 and #141 | The link of a sense that moved in FW Lite now follows it in the first sync. That known failure is gone |
| #168 and #132 | New in `ReplayKnownFailures.cs`: a reference that lost its last target is deleted, FLEx's references without a target and second references to the same entry aren't created, and linq2db logs an error (below). Because `AddOrMoveToEnd` calls liblcm's `Add` where #138 calls `Insert`, moving a sense that is used in texts no longer adds allomorphs, so three known failures are gone and one is smaller |
| #177 and #143, #144 | `change-header.ts`: keep `restored`, and use `isLink` for `removed`. `use-restore-entry.ts` needs labels for the two new kinds |
| #177 and #127 | `EntryRow.svelte`: "Variant of" goes where the meanings would be, inside the part whose matches count as shown. Git puts it after the line with the match |
| #177 and #157 | `parts-of-speech.test.ts` imported the demo data, which now loads app code. The name of the demo is in its own file, `demo-project-name.ts`. No conflict shown, but no UI test starts without it |
| #177 and #167 | An unfinished word stored by an older version has no variant lists. `continueDraft` starts from `defaultEntry()`. `drafts.test.ts` needs the two lists in its test words. No conflict shown |
| #177 and #125, #127 | `search-more-fields.test.ts` needs the two lists too |
| #191 and all of the above | Merges without a conflict |

**Added in the fourth batch of December 24:**

| Pair | Change |
| --- | --- |
| #181 and #187 | #181 has the change of #187 too. Merge one of them |
| #133 and #181 | In `BackgroundSyncService`, drop the project from the waiting ones inside the lock, right before the sync. The queue tests need project files, because a sync skips a project whose file is gone |
| #130 and #181 | `TwoProcessesCanRecoverTheSameKilledMigration` calls `CreateDbFile` first. No conflict shown |
| #184 and #196 | Both mark text with its writing system. Keep `lang` and `data-ws` side by side, and #196's `firstIn` in the service |
| #184, #196 and #127, #135 | `viewFirstDefOrGlossIn` leaves out fields that the view hides. The line with the search match gets both marks |
| #177 and #183, #190 | Test words need `variantOf` and `variants`. No conflict shown |
| #143, #144 and #185 | `AppNotification.error` takes an id and returns a function that closes the message. **No conflict shown: that function used the id passed in, which would have closed every message.** Restore also closes the new messages about deleted text |
| #133, #177 and #185 | The autosave tests answer with what is saved |
| #126 and #185 | The test of the note looks for its text, because the list has a status too |
| #162 and #186 | `BrowseView.svelte` sets the comment filter through `query.filters.comments`. The phone test needs real unread comments |
| #156 and #186 | `AFailureAfterTheWorkWasSent_IsntReportedAsAFailedSync` starts with a project that isn't new, or its comments count as read. No conflict shown |
| #133 and #193 | #133 removes `entry-persistence.svelte.ts`, and autosave already puts a refused type back. Drop #193's change there; the test expects #133's message |
| #174 and #193 | `select.svelte` has two reasons for an option: why it matches and why it is blocked |
| #168 and #193 | A variant that becomes a root or phrase keeps its links (new test, no change needed) |
| #171 and #189 | `MoveSense` as described in #189. The subsense of a moved sense stays in the old entry, so the test for its grammatical info changed |
| #181 and #180 | `CopyDb` opens the source with `DbConnectionString` and the copy without a pool |
| Harmony PR 9 and `CrdtCommitService` | Harmony counts the missing commits now. The copy of its rule here is gone |
| #151 and #156 | The simulated FW Lite user notes what was sent the way the app does |
| #151 and #180 | The simulator follows the server's merge in a fork, with the extra scenarios from `claude/atomic-sync-real-send-receive` |
| #151 and #123, #153, #156, #180, Harmony PRs 2, 3, 4 and 7 | Their entries leave `SimulatorKnownFailures.cs` |
| #178 and #168 | The known failure "grammatical info of another entry" is gone, because #168 changed how a sense goes to the end |
| #132 and #193 | Changed morph types reach FieldWorks, so they leave `ReplayKnownFailures.cs` |

**Added in the fifth batch of December 24:**

| Pair | Change |
| --- | --- |
| #154 and #168 | The batch of variants had dropped #154's check of the created link in `CreateComplexFormComponent`. A link to a sense of another entry was made, but then failed. It is back |
| #188 and `CrdtCommitServiceTests` | Harmony finds the exact gap now, so it resends two commits instead of the whole history of three. The test was outdated. It now compares which commits are sent |
| #198 and #168, #177 | The variant changes have names and groups. A word's history has its variant links too (`LinkIds` in `HistoryService`), with a new test |
| #198 and #143, #144 | Keep #198's `GetHistory` and pass `commit.IsRestore()`. The restore button and note stay in `ActivityItemChangePreview.svelte` |
| #199 and #156, #186 | As #199 describes, with its test. The test starts with a project that isn't new, or its comments count as read |
| #168 and #143, #180 | `SensesOnlyMovedInCrdt` is gone, `RemoveDeletedReferences` stays. The standard variant types are stored on their first use, so copies and forks need nothing special |
| #168 and later branches | Code that writes `AddVariantChange` itself must first call `StoreStandardTypesOnFirstUse()`. Restoring an entry needn't: its link was there before. Tests that import into a project without a FieldWorks id see seven variant types |
| #168 and #132, #141, #178 | The sync checks compare the types of a variant link as a set |
| #178 and #168 | FieldWorks' own code judges variant edits too (`EveryEdit`): create, change and delete links and types. No complaint |
| #200 and #180 | `SyncHostedService`: the catch for a differently spelled code is around both `ImportFwData` and `MergeInFork`. The test checks that no pending merge is started |
| #200 and #168 | `SyncFixture` keeps `mockFwProjectLoader`; with real files the new project's cache is closed first |
| #201 and #168 | `EntryOwnership.GetOwners` answers for `Variant` and `VariantType`; `ActivityChangeInfoResolver` and `LinkedEntryIds` include variant links |

**Added in the sixth batch of December 24:**

| Pair | Change |
| --- | --- |
| #217 and #168 | `ListItemCopiesTests` must know `VariantType`: how it is created, and the three ways a link refers to it. Nothing else to change: a link holds only the ids of its types. **No conflict shown: the test fails without it.** The changes of #143 (restore) hold only ids too |
| #217 and #168 | `EntryFakerHelper`: keep `createVariants` and call `UseSemanticDomainReferences()` after it |
| #217 and #119 | Both add tests at the same place in `SyncTests.cs`. Keep both |
| #217 and #132, #141, #150, #178 | The sync checks compared the description on a sense's semantic domain. A sense only refers to the domain now, so `SnapshotComparison` leaves out an exact copy of the domain's own description, which older versions stored there. Any other description on a sense, and the domain's own, still count. `FwLiteEdits` gives it the domains of the project. **No conflict shown: 59 checks fail without it** |
| #204 and #135 | Since #135 only the inner part of the New Word dialog scrolls, so #204 watched the wrong element and its wait for a steady height did nothing. It now takes the nearest `.overflow-y-auto`, which fits both layouts, and the test reads the scroll position there. **No conflict shown: #204's test fails without it.** Whether the jump itself still failed in WebKit wasn't tried |
| #207 and #180 | Repairing a project after a reset: the docs say that `regenerate-snapshot` refuses first if a merge is pending |
| #207, #200 and #168, #180 | `fwheadless-merge.md`: keep the sections of all |
| #208 and #156, #186, #196 | Only neighbouring lines in `ShadcnProjectView.svelte`, the demo API and `test.d.ts`. Keep both sides |
| #200 and #132 | `ReplayKnownFailures.cs`, replay `547cdc6ee4d9`: the crash is gone. What it hid is listed instead, see below |
| #218 and #156 | The home screen's rows say "Syncs with", not "Synced with" (`HomeView.svelte` and its test). Take #218's layout for the rest |
| #218 and #133, #181 | `UnreachableServerTests` gives `CombinedProjectsService` three more arguments. No conflict shown |

**Added in the seventh batch (custom fields and reversal entries):**

| Pair | Change |
| --- | --- |
| #202 and #168 | Custom fields take model version 5, after `Variants` (4). The migration `20261224174825_AddCustomFields` keeps its id and comes last; its designer file and EF's model snapshot are recreated |
| #202 and #201 | `EntryOwnership.GetOwners` answers for `CustomFieldDefinition` (no entry), and `IdsOf` in `ActivityChangeInfoResolver` knows it. **No conflict shown: `GetOwners` throws for a definition without it** |
| #202 and #143 | A restored word keeps its custom texts on the entry, sense and example. `EntryRestoreTests` covers that, and a field that was deleted in the meantime. **No conflict shown: `EveryObjectTypeIsConsidered` fails without it** |
| #202 and #198 | The six new changes need names in `change-labels.ts` and a section in `change-type-groups.ts`. **No conflict shown: svelte-check fails without it** |
| #202 and #193 | Both give the validation wrapper a flag for the sync. It is one now, `isSync` |
| #202 and #177 | `withUnmentionedFields` in the plugin adapter keeps variants and custom fields that a plugin leaves out |
| #202 and #131 | The mock in `StoredCreateExampleChange_ReplaysAnEmptyTranslationIdUnchanged` must answer `GetSnapshot`. No conflict shown |
| #203 and #217 | `FromLexSense`: keep `SemanticDomainReference` and add `CustomFields` |
| #203 and #132, #141, #150 | The sync checks compare custom texts only where both copies know them, because the sync doesn't read them from FieldWorks yet. A FW Lite project that loses its texts still fails. **They don't judge definitions, and the full entry has no custom texts.** Step 4 of custom fields must change that. **No conflict shown: 109 of 127 checks fail without it** |
| #202 and #125, #180, #217 | No change needed: search doesn't look at custom texts, and list fields store no values |
| #219 and all of the above | Merges without a conflict. The sync checks didn't judge reversal entries then; see the tenth batch |

**Added in the eighth batch:**

| Pair | Change |
| --- | --- |
| #202 and #168 | `CrdtEntryApi`: keep `StoreStandardTypesOnFirstUse`, and pass #202's `customFields` instead of the list of ids |
| #214 and #151 | The simulator's `HubSendReceive` needs `GetSharedHeads` and `BuildsOn`. They call the product's own code. Its small Lexbox database (`LexboxDb`) needs `ResetStatus`. No conflict shown, but the sync checks fail without them |
| #214 and #207 | #207's warning still says that newer words are deleted. Now the sync is refused instead, so it needs new wording |

**Added in the ninth batch:**

| Pair | Change |
| --- | --- |
| #133 and #185 | `EntryView.svelte`: #185's check for deleted text goes after `keepFocus`, compares with `bases.get(edited) ?? shown`, and passes `'part'` to the message. #133's test in `moved-while-typing.test.ts` then expects "was removed or moved". **The test change shows no conflict** |
| #133 and #148 | Merged without a conflict here. On their own branches, keep both functions and both early returns in `lcm-rich-text-editor.svelte` |
| #107 and #156, #173 | Keep the test and the guide's list of messages from here, with #107's new wording |

**Added in the tenth batch:**

| Pair | Change |
| --- | --- |
| #244 and #168/#154 | Model version 3 ("Component links") is `AddMajor` now, and the upgrade tests from version 2 expect a full rebuild. Whichever branch gets version 3 in the end must use `AddMajor`, the later ones `Add` |
| #233 and #168, #202 | Reversal entries take model version 6. The migration `20261225063426_AddReversalEntries` keeps its id and comes last; its designer file and EF's model snapshot are recreated. `ProjectSnapshot` has `VariantTypes` before the optional `ReversalEntries`. The upgrade test runs from versions 2 and 5 |
| #233 and #201, #143 | `EntryOwnership.GetOwners`, `IdsOf` and `EntryRestoreTests` must know `ReversalEntry`. **No conflict shown for the first and the last** |
| #233 and #198 | The seven new changes need names in `change-labels.ts` and a section in `change-type-groups.ts`. **No conflict shown: svelte-check fails without it.** The test of the view's words leaves "reversal entry" alone, and #233's test expects the field `form` |
| #233 and #168 | `SyncInternal`: the reversal entries come after the variants and use the CRDT entries read there |
| #233 and #132, #141 | The sync checks compare reversal entries too, with the ids of their senses, and pass. They leave out the order number, so nothing here judges the order of subentries. `FwLiteChanges` lists them. No conflict shown |
| #243 and #171 | The moves of #243 go inside #171's `MoveToEntry`, before `InsertSense`. #171's test `TextAnalysisThatLiblcmClearsStaysEmpty` expected the lost analysis that #243 fixes. It is now `TextAnalysisWithTheFormOfAVariantKeepsItsFormAndGetsTheMovedMsa` |
| #245 and #168 | The fix was here already. `SyncTests.cs`: keep the tests of both sides |
| #225 and #133, #181 | `DeleteProject` waits for running saves, runs between syncs, and tells the other windows from inside the delete. `DeleteProjectTests` needs the three more arguments. **The test shows no conflict** |
| #225 and #162 | `MissingSelect.svelte`: #162's list and value, with `msg` and `$t` from #225. "Pictures" is translated too |
| #226 and #143 | `AssignNumber` returns the change of the other word, so its id is taken from there. Not covered: restoring a word can renumber another one too, and the word list isn't told |
| #231 and #198 | #198's test used `/DeletedAt` as a field that no view has. It uses a made-up field now, because that patch is a restore. **No conflict shown** |
| #227 and #220 | As #227 describes. `main.ts` starts FW Lite only once, at the top. If selecting a new dictionary fails, the list is read again |
| #228 and #168 | The check of a request also covers the types and comments of variant links, with tests for both kinds of project. The descriptions of the API name both. **No conflict shown for the check** |
| #239 and #126, #162 | Two filter files: keep the lines for pictures and domain ids, and #239's lines for the part of speech |
| #133 and #185 | The new random test of autosave answers with what is saved. **No conflict shown** |
| #228 and #200 | #200's test of an old code expects `NotFoundException`, which #228 throws for a missing writing system. **No conflict shown** |
| #243 and #132 | Replay `46de7b5cf060`: three more words in texts now follow their sense to its new entry, as #243 intends. liblcm gives that entry a copy of the old form as an allomorph if none is exactly equal. The FieldWorks user had the entry's own form there, which differs only in its recordings. Listed as part of a known failure; worth a look in #243, because the entry ends up with the same text twice |
| #233 and #132 | Replays `46de7b5cf060` and `cf1566a28cb7`: on the way back, FW Lite gets FieldWorks' old reversal entries again, because they go one way. Listed as a known failure until they are synced both ways |
| #223 and #214, #207 | `fwheadless-merge.md`: keep the sections of all |
| Harmony PR 12 and 10 (#188) | Both add `AddManyChangesTests`, `FailedSyncDumpTests` and the same fix in `DataModel`. PR 12's fix and dump tests stay, they cover more. Both sets of the other tests are kept, PR 12's as `AddManyChangesWithRealClockTests`. Drop them from one of the two |

**Added in the eleventh batch, first half** (audio, custom fields in the sync, unfinished merges, a smaller rebuild):

| Pair | Change |
| --- | --- |
| Harmony PR 14 and 4 | `CrdtRepository.cs`: `AddSnapshots` keeps PR 4's `restoredSnapshots` and uses PR 14's `SetCheckpointFlags` and its third argument for `NotifyProjectedChanges`. `ShouldNotifyProjectedChanges` keeps PR 4's `ProjectsTables` |
| Harmony PR 14 and FW Lite | The search table and the collations use the new `IProjectedTablesRebuiltInterceptor`, so they are refreshed once after a full rebuild. **No conflict shown: without it, everything still works, but each rebuild needs more memory** |
| #242 and #119, #168 | `SyncInternal`: `RemoveNeverUploaded` goes before `WithVariantsAddedOnBothSides`, and `UseFwDataValues` after `RemoveDeletedReferences`. A recording in the comment of a variant link isn't covered |
| #242 and #238 | `SetLcmPictureFile` looks the path up with `MediaPath`, and keeps #238's check for a file that others share |
| #242, #197 and #200 | `SyncFixture.Create` takes `mockFwProjectLoader` and `configureServices`. #197's tests pass `mockFwProjectLoader: false` for `realFwFiles: true`. **No conflict shown for the tests: they don't build** |
| #222 and #168, #233 | Custom fields keep model version 5 and `Add`, because version 3 is the major one. `SyncInternal` starts with `CustomFieldsSync.Start`, and calls `KeepTextsThatCrdtDidNotTake` right before `UseFwDataValues`. `ProjectSnapshot` has `VariantTypes`, `CustomFieldDefinitions`, `ReversalEntries`, in this order |
| #222 and #235 | Make `sena-3-live` again with `LiveSena3Sync`: 3 fields and 611 texts more, and domains and complex form types in another order. Nothing else differs |
| #222 and #228 | `ASyncThatStopsInTheMiddle_SavesNothing` expects "Not found: aaa (WritingSystem)". **No conflict shown** |
| #222 and #132, #141 | The sync checks read custom fields from FieldWorks too (`ReadCustomFieldValues` in `Workspace`), and compare the fields and their texts. The full entry still has no custom texts, because no screen edits them yet. **No conflict shown** |
| #180 and #151 | `ObservedPendingMerges` passes a logger on. The four scenarios with a rollback and a second deploy are here too. **No conflict shown: the simulator doesn't build** |
| #247 and #167 | `EntryEditor.svelte`: `addSense` checks for visible fields before it takes the draft. The draft is now deleted by the dialog's submit, not in `createSense`: otherwise a blank meaning added in a view with only pictures would throw away a draft kept in another view. New test |
| #251 and #240 | `AudioDialog.svelte`: #240's two buttons, with `\|\| !canSave` |
| #251 and #198 | `change-summary.ts`: `export`, with #251's pattern |
| #197 and #222, #168 | `SyncInternal`: `KeepFwDataDefaults` comes right after the first sync of writing systems |
| #197 and #157 | `ShadcnProjectView.svelte` imported `useProjectEventBus` twice. **No conflict shown: svelte-check fails** |
| #197 and #133, #185 | `TurnOnAudioRoleTests` gives `MiniLcmJsInvokable` the save queue and the author. **No conflict shown: it doesn't build** |
| #197 and #141 | A writing system hidden in FieldWorks no longer stops the sync, but is shown again, as #197 describes. The footprint list says so now. `HiddenWritingSystem_ShownAgainInFlex` had nothing left to do, so it is `WritingSystem_HiddenTwiceInFlex` |
| #197, #254 and #225, #218 and others | Both sides of the events, dialogs, the demo and the storage keys. #254 replaces #197's dialog and button |
| #254 and #144, #185 | `displayAction` returns the function that closes it, and takes #254's `timeout` |
| #235 and #168 | Still open: `GetVariantTypes` can use `SortByName` |
| All with texts | Translation files: both sides, then `pnpm i18n:extract` |
| #236 and #180 | `ResumableRetryTests` belongs to the collection "FLEx Bridge". Chorus keeps the login in a static setting, and `ContainsCommitTests` sends with another one: a push in #236's test then stopped early, once on CI. **No conflict shown** |
| #254 and #132 | Replay `cf1566a28cb7`: new audio gets the fonts and the spelling dictionary of its text, as in FieldWorks today. Listed as a known failure. **No conflict shown** |

**Added in the eleventh batch, second half** (the rebuild release, variants, custom fields, reversal entries and merging in their final order):

| Pair | Change |
| --- | --- |
| #257, #154/#168, #202, #233, #224 | Model versions 3 to 7, each number in one constant that is also passed to `Add`. git leaves two `Add(4, ...)`, so read the block, and compare `VerifyModelVersions.verified.txt` line by line. The upgrade tests start from `constant - 1` and follow by themselves |
| #257 and #168, #222 | Make `sena-3-live` again from `develop`'s database: 14 changes for variants, 611 custom texts, 0 in FieldWorks. The old one stored a version 3 that no longer matched, so **the upgrade was skipped, with only an error in the log.** #257's setting makes that fail now. In the snapshot, only the three variant links differ |
| #168 and #201 | `EntryOwnership.GetOwners`: a link to a sense names the sense, not its entry. **No conflict shown** |
| #168 and #143 | `EntryRestoreService`: `GetLostLinks` looks the main entry up from the sense, also when the sense was moved to another entry meanwhile. **No conflict shown: restoring a word would silently lose the variants of its meanings.** Without the change nine tests fail |
| #168 and #198 | `HistoryService.LinkIds` also looks for variants of the entry's senses. **No conflict shown: a word's history would no longer list them** |
| #168 and #201, #225 | `MiniLcmApiNotifyWrapper.LinkedEntryIds` can't ask `EntryOwnership` any more, or it announces senses as entries. **No conflict shown** |
| #168 and #144 | The event after a restore also names the other end of variant links. **No conflict shown: an open window stayed old** |
| #202 and #255 | **A merge in FW Lite left the custom texts on the deleted word or meaning. `EveryPropertyOfAMergedEntryOrSense_HasARule` fails.** Take `CustomTextMerge`, its use in `CrdtMergeApi` and `EntryMergeUndo`, the chosen custom texts in `FwDataMiniLcmApi.MergeEntries`, and `MergeCustomTextsTests` into whichever merges second. No change type is new or different |
| #222 and #256 | **The sync removed the custom texts of a merged entry or sense from FieldWorks too. No conflict shown.** With the row above, FW Lite's joined text goes to FieldWorks like any other. `MergedTexts` carries custom texts over that the other side changed. `KeepTextsThatCrdtDidNotTake` has to run before the merge is repeated in FieldWorks. A field of the type `String` has room for one text, whatever its language. Take `MergedTexts` and `MergeCustomFieldTests` into whichever of the two merges second |
| #233 and #224 | Reversal entries name senses, so #224's two guard tests ask for a rule: only the sync writes them, FieldWorks repoints its own, and the sync takes that over. Tested for merges made on either side. An app that edits reversal entries will need a change that repoints them |
| #233, #242 and #256 | `SyncInternal`: FieldWorks' merges first, then the first diff, then `RemoveDeletedReferences`, `KeepTextsThatCrdtDidNotTake`, the merges of FW Lite, `UseFwDataValues`, the second diff, and reversal entries last |
| #224 and #143 | **Restoring a word left out its links to a word that was merged meanwhile. No conflict shown.** `EntryRestoreService.FindTarget` follows the merges of both ends and of the meaning now. `MergeRestoreTests` covers it in both directions and goes in with the later of #143 and #256. If that merge is undone afterwards, the link stays with the other word |
| #255 and #143 | **Restore on a word that was merged threw,** also when FieldWorks had merged it. It undoes the merge now. A word that others were merged into comes back with what it got from them |
| #255 and #111, #171 | `SetSensePartOfSpeech`: #111's method already leaves senses alone that share the grammatical info |
| #255 and #193 | One `IsAffix`, #193's |
| #224 and #198 | The eleven new changes need names in `change-labels.ts`, sections and facts. **No conflict shown: svelte-check fails** |
| #256 and #132, #141 | Two footprint tests of a merge in FLEx expect `Merge:Entry`, `Repoint:Sense` and `TakeMerged:Entry` instead of moves and a delete |

**Custom texts in a merge, decided:** they follow the merged word or meaning in FW Lite itself, also in a project without FieldWorks, and an undo puts them back. The test that was skipped as pending passes. #224 explains the choice.

**What FLEx itself loses:** its merge leaves out the merged one's custom texts of the type `MultiString`. For merges made in FW Lite, `LexEntryMerge` moves them.

**Faults found and fixed on their own branches:**

- #203: reading custom fields made liblcm write an empty element for each multilingual one without text, whenever the entry was saved next. The same came from clearing a text that isn't there. The 22 replays in the known failures are clean now.
- #255: merging into an entry without a headword replaced its form object by that of the merged one. A replay found it.
- #256: two recordings were joined as text, which plays neither.

**The sync checks merge words now:** three simulator scenarios (merged in FW Lite, in FLEx, and a meaning that moves on, while others edit), two comparisons with FLEx's own merge, one of them with analysed texts, and the replay of a commit in which two entries were merged.

**Known failures, changed:** the lists of empty custom texts (22 replays) and of replay `f84968209677` are gone: pronunciations, media and grammatical info of a merged entry stay. That replay wasn't in the normal run, so it is a test of its own now. **New, for Tim:**

- FieldWorks' own merge still writes an empty element for multilingual custom fields without text, as it does in FLEx (three simulator scenarios and replay `f84968209677`).
- Replay `f84968209677` logs linq2db's "slow mode" error four times. The simulator lists it already.

Replay `ebc1e2ee26cf` stopped with #200's `WritingSystemCodeException` here. The project was healthy; #200 is fixed since the twelfth batch.

**Added in the twelfth batch** (a stopped Send/Receive, the fork branches, a killed migration, writing systems):

| Pair | Change |
| --- | --- |
| #256 and #202 | Recordings and custom field texts follow a merged word by the same rules (`CarryOverCustomFields`). Where a field has room for one text, a text goes before a recording. The later of the two takes this along, with `MergeCustomFieldTests` and `RandomCustomTextMergeTests` |
| #243 and #168 | Deleting a word or meaning first keeps the grammatical info that others share, then empties the variant links |
| #180 and #258 | As both descriptions say: in `SetupFwData`, first decide what a pending merge means, then recover. A project file that has to be rebuilt counts as replaced |
| #223 and #258 | `RemoveDeletedSettings` runs before the Send/Receive is marked as begun |
| #214 and #180 | Keep both sides; the check that a project is being reset comes before a pending merge is marked as replaced |
| #187 and #258 | A connection never creates a database file, so the test `DeleteProject_NextDatabaseIsNew` creates it. No conflict shown |
| #222 and #242 | The simulated project of the tests: each class has a template of its own |
| #202 and #256 | **No conflict shown.** A phone that was offline, or an older app, merges two words without the custom texts of a field that it doesn't know. FieldWorks joined them, the sync took that for something to undo, and the text was gone on both sides. `MergeSync.TakeCustomTextsAlong` now writes what such a merge left behind, before anything is compared |
| #202 and #256 | Custom texts follow #256's fix in 3691c548f: a changed text no longer replaces a joined one because it has the same words. What 02c48b5cb did for an undo after a stopped sync is gone again, `KeepTextsThatCrdtDidNotTake` looks at all entries |
| #180 and #256 | Undoing a merge whose sync was stopped holds only with #180, which finishes that sync first. `InterruptedSyncTests.AMergeOfTwoWords_IsUndoneAfterTheSync` tests it and goes in with the second of the two |
| #202 and #256 | The new rule for what counts as a merge in FieldWorks also asks for the custom texts, except formatted ones in several languages, which FLEx' own merge drops. A custom text that somebody chose isn't a joined one |
| #200 and #132 | Two replays run now. They log linq2db's "slow mode" error, as others do: `ebc1e2ee26cf` and `755231cf4c83` are new in that list, both run and checked |
| #224 and #168 | The viewer fix of #224 is in the part of `ActivityItemChangePreview` that #168 rewrote: `oncePerEntry` around both ends of a link |

**Added in the fourteenth batch:**

| Pair | Change |
| --- | --- |
| #259 and #255 | A merge that changes the lexeme form or morph type of the remaining word, and the undo that puts it back, write #259's note as well (`AddUsersCommit` in `CrdtMergeApi`). A merge that the sync writes gets none. `AddCommit` exists once, with an optional label. Take this and its two tests in `LexemeFormEditTests` into whichever comes second. **No conflict shown for the note** |
| #259 and #180 | One `FieldWorksClientId`, in `CommitHelpers`. **No conflict shown** |
| #259 and #156 | The test passes the sent commits to `UpdateSyncDate`. **No conflict shown: it doesn't build** |
| #260 and #154 | `MoveSenseWithItsLinks` and `FindWhereverItsSenseIs` stay, and pass the id of the moved item |
| #262 and #265 | `LcmMediaService.AddLocalCopy`: the length check, then the owned paths |
| #261 and #193, #158 | As #261 describes |
| #144 and #168, #177 | **In a FieldWorks project, Restore would refuse a word with a variant link to something that is gone (read in the code, not seen). No conflict shown.** `recreate` leaves such links out and names them, with a test |
| #144 and #177, #185 | `EntryMenu.svelte`: one question, with the warning about links, then the notice. `notifications.ts`: as here |
| #162 and #186, #158 | The active filters come after the bar for unread comments. The chip of a domain without a code uses `semanticDomainLabel` |
| #162 and #225 | The test of the filter's language has to mean the filter, because the chip has the same words. **No conflict shown** |
| #177 and #127, #196 | `EntryRow.svelte`: a variant with an empty meaning says what it is a variant of, inside the part whose matches count as shown |
| #107, #156 and #173 | The new tests pass the options of the sync dialog by name. **No conflict shown: svelte-check fails** |
| #263 and #177 | The word in the test needs its two variant lists. **No conflict shown: svelte-check fails** |
| #260 and #151 | The known failure of the simulator in `ThreePeopleChangeTheSameLists` (two meanings with one position) is gone. That is what #260 fixes |
| #255 and #202 | `CustomTextMerge.Revert` follows the new rule: a combined meaning that can't come back leaves its text where it is. Two new tests, with the remaining word deleted before the undo |
| #255 and #143 | Merge, delete the remaining word, restore both: each has its own again, in either order. The test listed it as a known limit |
| #268 and #202 | **The merge screen lost custom field texts without a word. No conflict shown.** `merge-plan.ts` joins them, shows them, and lists what won't be kept. With room for one text, a text goes before a recording. `MergeEntries` has a new argument, `customTextsChosen`: without it, a text that the user drops would be joined again, because callers that don't show these texts still get them joined. The app can ask for the custom fields (`GetCustomFieldDefinitions`) |
| #268 and #143, #144 | One question decides between the two bars: `useMergedInto`. A merged word never offers Restore, in Activity neither. An old link shows the merged word's own name, "This word was merged into X", a link and Undo, and no comments |
| #268 and #133 | Text typed in a word that is merged away stays on the page and is saved by "Undo merge". In a deleted one it is reported as before, when the user leaves the field. Merging waits for running saves of autosave too, and goes through the save queue |
| #268 and its helper for duplicates | The check for duplicates gives objects instead of texts here, so `getMergeQueries` compares them by `bare`. **No conflict shown: svelte-check fails** |

**Added by the second reader of the fourteenth batch** (e945393b3):

| Pair | Change |
| --- | --- |
| #268 and #202 | **A custom text that the user kept on purpose was joined after all, by the next sync.** Keeping the text of the word that stays changes nothing there, so the merge had no trace of the choice. `FindCustomTextsLeftBehind` then took it for a merge by a device that did not know the field, and an undo did not take the joined text back. `CustomTextMerge` now writes that text too when the user left out what the other word had. No new change type or format. One consequence: an edit of that one text that somebody made offline before the merge now loses to the choice, as it always did when the text of the other word was chosen |
| #268 and #202 | The merge page names the custom fields whose values only FieldWorks has: texts are "kept, but not shown here" (all of them in a FieldWorks project opened directly), and of a date, number or list item it says that only that of the word that stays is kept if both have one. It then says "Everything shown here is kept" |
| #268 and #133 | Text typed in a word that was merged away is saved when somebody else undoes the merge. It was dropped without a word. #268 has its own fix (70328c00e) for its editor |
| #268 | The "Update Word" dialog says when an edit was not saved, and has a test |
| #268 and #198 | Activity says "Merged X into Y" above the changed fields |
| #186 and develop | **Activity did not open any more** when an author had commits with two names. With #186, that is everybody without a Lexbox account who edits first and gives a name later. On develop, somebody who changes their name on Lexbox (read in the code, not seen). `ListActivityAuthors` lists each author id once, with the latest name. **#270 has it for develop. Once that is in, 76fc3653e goes from here** |

There is no filter for custom fields yet, so `ActiveFilters` needs no chip for one. The model versions didn't change, so the saved sena-3 project stays; `LiveSena3Sync` passes.

**Added in the fifteenth batch:**

| Pair | Change |
| --- | --- |
| #267 and #180, #200, #214 | As in #267's description. `SyncWorker`: finish a merge that FieldWorks has, look for skipped changes, then the media (not after a reset), then the merge. The sync service looks again right before `beforeSave`. `UnreadableChangeTests` is the one of `claude/lab-groundwork-together` |
| Harmony PR 11 and 16 | A change is noted as the one being applied before it can be refused as unreadable, so the log names it |
| #267 and #168, #202 | Five change types of the unreleased versions 4 and 5 can hold the lists of rich text. The lists have no new value. **No conflict shown: `ANewValueNeedsAModelVersion` fails without it** |
| #269 and #168, #202, #219 | Its migration comes last; designer file and model snapshot are recreated. The test of an interrupted migration starts at the migration right before. A variant link keeps its foreign key: it is stored as deleted until its sense can be read (new test) |
| #271 and #180, #267 | `MergeRoutes` still needs `using SIL.Harmony`. No conflict shown |
| #271 and #187 | Opening a project never creates its file, so #271's test of an old database makes it itself. **No conflict shown: the test fails without it** |
| #270 | The same as 76fc3653e, which was made here first. Nothing is there twice |
| #272 and the rest | Merged by way of `claude/lab-swap-on-everything`, see #272. New: `beforeSave` gets the record of lexeme forms after #267's check |
| #273 and #167, #135 | What was typed is a draft before it is sent, and gone once the meaning is there, also when the dialog was closed meanwhile. It isn't offered while it is being added. When the connection is lost, the draft remembers what was sent, so a second try doesn't add it twice. If the word itself was sent before and is there after all, no meaning is added. The button shows only when the view shows the gloss or definition. Custom fields can't be typed in this dialog, so none can be lost there |
| #273 and #177 | The picker of a link updates the picked word, but leaves a picked meaning that somebody deleted: `useRefuseLink` says why it can't be linked. **No conflict shown: `variants.test.ts` fails without it** (CI of 52062316f) |
| #256 and #202 | The new tests of `MergedEntries` and `MergedTexts` pass the arguments for custom fields |

**Added in the sixteenth batch:**

| Pair | Change |
| --- | --- |
| #277 and #133 with #144, #185, #268 | As #277 describes: `save` first checks whether anything changed, `refresh` compares with `bases.get(edited) ?? shown`, and a late answer after a deletion doesn't forget the text that waits for "Undo merge". Two new tests expect the message that names what was removed |
| #277 and #268 | **"Undo merge" compared the typed text with the newest version, so typing that was taken back replaced someone else's text. No conflict shown.** `undoMergeAndSave` uses what the typing started from |
| #274 and #261 | Only an import in `multi-select.svelte` |
| #256 and #202 | A first text in a custom field stays beside the one that a merge in FieldWorks brought (`KeepFirstCustomTexts`). With room for one text, the text replaces the merged word's recording. **No conflict shown: the text would be lost.** Goes in with the later of the two |
| #275 and #180, #267 | As on `claude/lab-groundwork-together`: a merge's record waits in `pending_merge` beside its snapshot |
| #275 and #272 | `beforeSave` writes the record, then passes the lexeme forms on |
| #275 and #222 | An edit in the simulated project is two commits here, the gloss and the custom text, so `WhatFieldWorksLacksTests` counts two. **No conflict shown: six tests fail** |
| #276 and #172 | `UploadPendingResources` skips damaged and missing files and returns the connection's status |
| #276 and Harmony PR 6 | **One file that fails stopped the uploads of all later ones again, because #276 uploads each file itself. No conflict shown.** `UploadPendingResources` now has the same rule as Harmony, with a test |
| #258 and #151 | `chorusmerge` now takes the newest .NET that is installed. The simulator's `PrivateRuntime` stays: it still keeps an even newer one away. Its comment is corrected |
| #279 and #167 | Merges without a conflict. `focusFirstField` was not at fault, see #279 |

**Added after the sixteenth batch** (restoring a merged word in a FieldWorks project):

| Pair | Change |
| --- | --- |
| #144 and #168 | Restore in a FieldWorks project also leaves out variant links to a meaning that is in another word now. **No conflict shown: a link that somebody had removed there came back** |
| #144 and #268 | A test that adding a merged word again takes nothing from the other one, with none, one or all meanings combined |
| #268 and #144 | `useMergedInto` looks again after every change, so the page of a merged word notices that the other word was deleted later. In a FieldWorks project it offers Restore then |

**Added in the seventeenth batch:**

| Pair | Change |
| --- | --- |
| #144, #268 and #133 | `EntryView.svelte`: #133, #144 and #268 each fix a late answer to Restore or "Undo merge" that lost text. Here one function, `bringBack`, does both: every refresh waits until all of the text is back, also those that autosave or another window starts, then the word is loaded again. If the connection is lost meanwhile, it stops waiting, because Blazor never answers then |
| #133 and #144 | **The new test of #133 types right after Restore, but here the word is still read-only then. No conflict shown: two tests fail.** The change that makes the answer outdated comes from another window instead |
| #268 | A test that Activity, sorted oldest first, shows the undo of a merge at the end |
| #280 and #144, #162, #225 | Both sides added imports in `ShadcnProjectView.svelte`, methods in `event-bus.ts` and `in-memory-demo-api.ts`, and lines in `docs/site/fw-lite/index.md`: keep both. `getEntry` keeps the signature from here |
| #280 and #202 | `merge-labels.ts`: `sizes` from #280, `field` with custom fields from here |
| #280 and the filter of Activity | In the 8 `.po` files keep both sides, but not "All activity types", which is no longer used here. The next extract would remove it anyway |

**Added in the first half of the eighteenth batch:**

| Pair | Change |
| --- | --- |
| #133 and develop's delete event | `CombinedProjectsService`: keep the event from here, and the new name `WaitForSentSaves`. Three tests here must give `ProjectSaveQueue` a logger |
| #276 and #156, #172 | `LcmMediaService`: the answer stays the connection's status; the comment, `errors.Count(IsTimeout) == 2` and `IsTimeout` come from #276. `MediaUploadTests` is #276's |
| #282 and #125, #192 | Their side, because it covers examples and folding too, but all rows are written with `CopyOptions`. The tests of both, comparing the columns from here. **No conflict shown: the loop over changed writing systems was there twice.** In `MiniLcmJsInvokable` the side from here |
| #296 and #256 | **No conflict shown, some syncs would fail for good:** see #296. The change comes with `claude/lab-try-reused-ids` |
| #296 and #202 | **No conflict shown: `RandomCustomFieldSyncTests` failed in 2 of 12 seeds,** because it restores a word by creating it under its old id. It says so now (`AllowExistingIds`). The app itself restores in another way |
| #290 and #269 | **No conflict shown: `ALinkToASenseThatTheServerCantReadWaitsForItsUpdateToo` failed.** It expected the complex form type that liblcm used to add in a sync. #290 stopped that on purpose, so it now checks that no type appears on either side |
| #251 and #254 | Solved on #254: the shared cases have the recording of several scripts inside the first one. A check in `join-audio.test.ts` looked for the old way of writing a row and would have passed always; it is corrected |
| #251 and #240 | `AudioDialog.svelte` stays as here: audio can't be discarded while it is being saved. So #251's new test for that skips itself here |
| #191 | Only the translation files. The button replaces the bar |
| #267 and #258 | `FlexBridgeMetadataCacheTests` stays in the collection "FLEx Bridge". It may run beside the new collection for liblcm, because of #164 |
| `claude/sync-mutation-tests-2` and #256 | `MergeSync` and `MergedTexts` stay as here, with the newer version of the same fix |

**Added in the second half of the eighteenth batch** (links, variants, merging and homograph numbers with reactions, instead of the older line):

| Pair | Change |
| --- | --- |
| The whole line and #202, #219 | Model versions 3 rebuild, 4 the line, 5 custom fields, 6 reversal entries. The migration `IndexSnapshotLookups` comes last and keeps its id; its designer file has the fields of the others |
| Harmony PRs 11 and 12 with 17 and 19 | The sample has model versions up to 3 now, so `FailedReplayTests` and `FailedSyncDumpTests` add theirs as 4. **No conflict shown: ten tests fail** |
| #284 and #269 | `ComplexFormComponent.ComponentSenseId` has no foreign key, `Variant.MainSenseId` still has one. An `AddVariantChange` for a sense that this app can't read is stored as deleted until the update |
| #288 and #202 | The custom texts of the result go into `Edits` of the merge, and what takes them back into those of the undo (`CustomTextMerge`). Nothing passes on or returns custom texts in the replay: like all texts they stay on the merged word, and an undo shows them again. An app that has version 4 but not 5 can't read such an edit, so it leaves the whole merge until its update |
| #288 and #202, #222 | `FindCustomTextsLeftBehind` looks for the fields that the author knew in the `Edits` of the commit's merges |
| #288 and #272 | A merge of another word can hold an edit of a lexeme form. **No conflict shown:** `GetEntryChanges` also returns those edits, but only the applied ones, and `UndoMerge:Entry` brings a word back for `LexemeFormHistory`. The note about what was on screen (`LexemeFormEdit`) is written for edits inside a merge or undo too, also when that word was merged itself since |
| #288 and #143 | `EntryRestoreService`: `DeleteWithMerged:` counts as a delete. **No conflict shown** |
| #293 and #143 | A restored word gets its homograph number from the replay, so `Undelete` writes none and `HomographResolver` is gone. The test word of `RestoresEverything` is a real third homograph now |
| #293 and #226 | `OnHomographRenumbered` stays for FieldWorks projects. The CRDT answers it from `GetEntriesChangedWith`, and a restore names the renumbered words as well |
| #293 and #119 | `RemoveDeletedReferences` stays, but isn't needed any more once #281 is in |
| #283 and #198 | The history of a word names the links it has now, and those it had in a stored state. A link to a meaning follows that, so its history goes along. Variant links have their entry again: one query less in `LinkIds`, and `EntryOwnership` names the entry |
| #283, #288 and #201 | `SyncResultsProcessor`: `BeforeMoves` also covers component links of a moved sense, and where a merge that was undone had gone |
| #283 and #260 | `PickSenseOrder` and the order of a moved component get the id of what is moved |
| #293 and #180, #202, #222, #233 | `SyncInternal`: entries without numbers, then the numbers, then deleted references and custom texts, then the merges, then the entries for FieldWorks, its numbers, and reversal entries last. Custom texts and media are put into the entries that `RepeatInFwData` returns |
| #298 and #133, #144, #177, #277 | `EntryView`, the autosave, notifications and pickers stay as here, plus two things from #298: typed text waits while a word is being brought back, and a save that failed after "Undo merge" is made again |
| #298 and #202 | The list of lost formatting covers custom texts |
| #298 and #198 | `UndoMerge:` and `DeleteWithMerged:` have names and groups in Activity. The old merge test in `activity.test.ts` is gone: `merge-activity.test.ts` checks the same with the new changes |
| #300 and #180 | `UseMediaUploadLimit` goes before `UseProjectContext` in FwHeadless |
| #299 and all of it | `ReferencesTests` lists the reversal entries and what merges remember |

**Added in the nineteenth batch** (sort by gloss, restore an older version):

| Pair | Change |
| --- | --- |
| #301 and #239 | The filter for rows in gloss order has to pass on `EntrySensesPartOfSpeechIdConverter`. **No build error without it:** the part of speech filter then finds nothing in CRDT projects. `SenseRowFilterMapTests` fails now for every map or converter that is left out |
| #301 and #174, #190 | The same class needs `EntrySensesSemanticDomainsId` and `EntrySensesExampleSentencesSentenceTranslation`. Build error |
| #301 and #177/#285 | A row in gloss order has the "Variant" badge. A variant without a gloss says "Variant of ..." instead of "No gloss" |
| #301 and #184, #196 | The gloss and the headword of such a row say their writing system (`lang`, `data-ws`), so screen readers and the FieldWorks fonts work there too |
| #301 and #135, #263 | Its part of speech is hidden when the view hides that field, and shows the current name after a rename. **No conflict shown** |
| #301 and #190 | `TASK_SORT` needs `as const satisfies SortConfig`, because the list can be sorted by something now that a task can't. svelte-check error |
| #302 and #202 | Custom fields stay as they are when a version is restored, because no screen shows them. The dialog says so for a word, meaning or example that has custom texts. A line in the history that only changed a custom text offers nothing |
| #302 and #193 | The morph type is restored here, because the sync takes it to FieldWorks. On #302 alone it is left out |
| #302 and #288 | Undoing an older change of a text that a merge joined keeps what the merge added (`KeepTextsOfMerged` in `VersionRestoreService`). **No conflict shown:** whichever of the two is merged second needs it. "Restore this version" stays exact. After undoing an older note and then the merge, the joined text stays in the remaining word too |
| #302 and #231, #143 | Conflicts in `HistoryService`, `HistoryView`, `utils.ts` and `use-restore-entry.ts`, both sides kept |
| #272 and #288 | Undoing a merge after a lexeme form swap keeps the former form, also when two devices undo the same merge or made the same one (`GetAppliedMergesInto` in `CrdtMergeApi`). **No conflict shown** |
| #111 and #288 | Both hold the same methods for grammatical info; keep the side of this branch in `MorphoSyntaxExtensions.cs` |

**Also met here for the first time, tested, nothing to change:** rows in gloss order with merging and its undo, homograph numbers, comments and the filter for unread ones, the count of what a filter hides, custom texts and links on their words, the letter finder; restoring a version with variant links and recordings.

**Added in the twentieth batch** (screens for custom fields):

| Pair | Change |
| --- | --- |
| #303 and #133, #277 | A single custom text that was typed offline and conflicts with one in another language no longer makes the backend refuse the word's other edits (`merge-edit.ts`). The conflicting text is given back in a message. **No conflict shown** |
| #303 and #134, #298 | "Add this meaning" to an existing word says which custom texts are left out. **No conflict shown** |
| #303 and #302 | Restoring a version still leaves custom fields as they are, and says so |

**Added in the twenty-third batch** (the reviewed mark, reversal lookup, subsenses, the list of a custom field, live updates of older changes). **Model versions:** #314 needs none, both changes stay in 5; the reviewed mark is 7, subsenses 8. **Migrations,** in this order at the end: `AddReviewMark`, `AddCustomFieldTargets` (made again, same name), `AddParentSenseId` (made again as 20261229233000, because its own time lies before `AddReviewMark`):

| Pair | Change |
| --- | --- |
| #304 and #288, #285, #282 to #284, #202, #233 | The rule for what needs another check knows merges and their undo, moved and merged links, variants and custom texts. A reversal entry or the definition of a custom field changes no word. `WhatTouchesAWordTests` fails for a change type that nobody decided about |
| #309 and #133, #301, #162 | An open word with typing that isn't saved, going on by word in gloss order, and what a filter hides, see `claude/lab-reviewed-on-everything` |
| #308 and #304 | A parent that comes from FieldWorks counts as a change of the word, like a new order. The rule can later count less, but not more. **So the first sync after the update, which fills in the parents, asks for another check of reviewed words with subsenses** |
| #310 and #288 | An entry of the index leads to the meaning that its meaning was merged into. The link itself only changes when FieldWorks has made the same merge, and until then the entry said "No linked words". **No conflict shown** |
| #310 and #162 | Choosing another language while a word is open brought the old language back, because clearing the word went back in the history. `MasterDetailView` has `clear()` for that. **No conflict shown,** a Playwright test of #310 fails |
| #308 and #135 | The links in the dictionary preview use the place of the meaning, the text shows its number (1.1). The preview numbers what the view hides, too |
| #308 and #299, #302, #288, #143 | `ParentSenseId` is listed with its reason in the tests for references, restoring and merging |
| #308 and #296 | The API refuses the id of a deleted meaning, so the test of a restored parent writes what a restore writes |
| #314 and #299, #288 | The same for `ListId`, which is a list in FieldWorks and no object here |
| #320 and #288 | A change that arrives for a word or meaning that was merged here later goes along with the merge, so the word it is in now has to be announced too (`ChangedAgainHere` in `SyncResultsProcessor`). **No conflict shown;** whichever is merged second needs it |
| #320 and #282 | In that class `ChangedAgainHere` goes before the filter that leaves out comments |
| #320 and #310 | A change of a reversal entry is found by its change, not by its snapshot, so an older one is announced as well |

**Also met here for the first time, tested, nothing to change:** words with subsenses merged in FW Lite (also into a subsense, and undone after the sync) or in FieldWorks, where both sides end with the same tree and the next sync is empty; a word with subsenses deleted and restored; a subsense opened from the list in gloss order; a moved meaning in the index; a definition whose label or list changes, and marks; older marks, comments and merges in live updates; an open word that a FieldWorks sync changes. By reading only: custom texts on a subsense, a variant of a subsense (its number is a text now), Add words, custom views with a field that got another list.

**Known limits of subsenses with the rest:** after a merge in FW Lite, the subsenses of the meaning that was merged away show at the top level until the next FieldWorks sync. A word that was deleted in FieldWorks too comes back without its tree

**An independent reader then fixed two faults:** a file deleted on both devices stopped every announcement of that sync (7948ec51d, from #320), and texts that FieldWorks wrote on a meaning were lost when FW Lite had merged it into one that is in another word by now (704b23033; it is older than this batch and belongs on #288). Two more commits only add tests (6607c5dd5), one of them a random test of the tree of meanings with two devices, a server and FieldWorks, and list an echo of the known failure about subsenses, `SetSenseParentChange` (04bbbca87). That entry isn't approved by anybody.

**Added in the twenty-fourth batch** (allomorphs, the device's language, what's new, grammatical info in merges, search in custom fields, a dictionary without FieldWorks, sharing links that are switched off, button labels, approving a plugin's request, unreadable FieldWorks records, restoring custom fields, the tester's data fixes). **Model versions:** none is new, 7 stays the reviewed mark and 8 subsenses. 9 is kept for the default view and 10 for fields that are read-only. **Migrations:** `AddCustomFieldsToEntrySearchTable` (#321, made again as 20261230022843) is the last one of FW Lite, and `AddProjectLinks` (#315, made again after the index for the sync of commits) the last one of the server:

| Pair | Change |
| --- | --- |
| #321 and #310, #308, #314 | The migration of #321 is made again behind theirs. It empties the search table, which is filled again when the project opens |
| #321 and #192 | The index is only refreshed when searched text changed. Custom texts count as searched text, because the comparison uses the whole search record |
| #321 and #273 | The list by gloss searches and filters custom texts too, in both kinds of project |
| #321 and #296 | The test of the index restores through the calls that allow used ids |
| #319 and #243 | A meaning that first moves to another word and is then combined. The newest #243 keeps the info of all other words during the move, so `LexEntryMerge` is as in #319 and the words also get a form of the new word. An earlier try (`HoldInfoOfWords`) left words with info of the old word: don't take it again. **No conflict shown** |
| #344 and the batch's own lock for the server's migrations | Both did the same. #344's `OneAtATime` stays, for the migrations and what is added after them. Added here: it goes on when another server has just created the database. **#344 needs that too** |
| #342 and #319 | Different steps of `LexEntryMerge`, both stay |
| #233 and #302, #143 | A restored word or meaning gets its reversal entries back, solved in `claude/lab-restore-reversal-on-everything` |
| #298 and #328 | The page for merging in a FieldWorks project no longer says that the other lexeme form will be lost. It says **Kept as an allomorph**. A text that is replaced in the form that stays is still listed as lost |
| #319 and #292 | The same when a meaning has the empty info that new ones get |
| #288 and #308 | A meaning that has only texts can be merged within its tree in FieldWorks: into a sibling, its parent or a subsense. The newest rule of #288 recognises that too. Nothing to change, new test |
| #288 and 704b23033 | Both fix texts that FieldWorks has when words are merged, at different places. Both stay |
| #324 and #164 | Loading a project reports a store of writing systems that can't be saved, and a record that can't be read, in one class (`LfLcmUi`). Both stay |
| #328 and #193 | The reason why a morph type can't be chosen: the text of #193, and the extra reason of #328 says "in FieldWorks" as well, because "FieldWorks Classic" is also a view here |
| #329 and #202 | What is typed in the dialog for an allomorph is kept like in the other dialogs, also when the connection is lost |
| #329 and the morph types | `MorphTypeKindExtensions.IsAffix` replaces `LcmHelpers.IsAffixMorphType`. A stem with allomorphs can't be made bound, or the other way round |
| #323 and #184 | The page's `lang` attribute follows the language that the app starts in |
| #327 and #309, #310 | What's new also announces the reviewed mark and the meaning index |
| #331 and #218 | The row for a new dictionary is a `HomeRow` |
| #331 and #299 | The grey dot for a project without a server stays |
| #331 and the list that says what is hidden | An empty dictionary has its own text there |
| #315 and the index of the commits | Its migration comes after that index, so its model has the index too |
| #315 and the index of the commits | **No conflict shown;** `SeveralPodsCanMigrateTogether` failed. With two pending migrations, servers that start together applied `AddProjectLinks` twice. #344 holds one lock for all of them, so whichever of the two is merged second needs #344 |
| #331 and the test of the sync dot | **No conflict shown.** A project without a server says "Only on this device", so the demo's simulated sync names its server now, and both texts are tested |
| #336 and the closing of dialogs with Back | A plugin keeps its waiting requests when an entry that it opened is closed. **No conflict shown,** a Playwright test of #336 failed. Back closes that entry here, so the newer test of #336 for a step back expects that, too |
| #329 and #327 | Notifications stay off the buttons of an open dialog |
| #332 and #327, #329, #331 | Their new labels follow the standard. `eslint` checks labels, so any branch merged later has to follow it as well |
| #332 and #308 | The number of a meaning in a label is a text (1.1) |
| #332 and #298, #316 | The help page about merging has the new labels and the new limits |

**Also met here for the first time, tested, nothing to change:** search in custom fields after merging words, undoing that and going back to an older version (random edits on two devices; after every step the index has exactly the texts of the words); custom texts that come back with an older version, with subsenses, marks and merges in the project; the reviewed mark with random merges and trees; an allomorph list beside merged words; the button for a new comment in a narrow panel; the longer preview of a word. **By reading only:** an unreadable record in a project with subsenses, reversal entries or allomorphs (all of them are read before a sync changes anything, and every later access stops), restored custom text and the reviewed mark (`SetCustomFieldText` counts as a change of the word), the note beside **Undo merge** in a dictionary without FieldWorks (it is only shown for projects that FieldWorks has).

**Known limits:** in a FieldWorks project that is opened directly, a recording chosen in a custom field still loses to the one of the word that stays if its file isn't on this computer. One random history (seed 5 with 8 histories) loses 3 meanings. It needs a state that FwHeadless can't reach by itself with #180, as new tests on #180 show.

**Added in the twenty-fifth batch** (a default view for the team, fields that are read-only, the question for a view at the first start, comments on a meaning, buttons for special letters, working with the keyboard only, a tree that moves don't change, restoring in the order of FieldWorks, a notice for lost access, final formats of three changes, the tester's data fixes). **Read this first:** This build and the one of batch twenty-four don't understand each other's subsenses: they show as ordinary meanings, with "Unknown" in History. A reviewed mark that the older build took away counts as reviewed again here. A project opened with the older build opens, but its upgrade is skipped with an error in the log, and the next replay loses its subsenses. Start with a new data folder, new test projects and an empty test server. **Model versions:** 9 is the default view, 10 the read-only fields. **Migrations:** `AddViewAssignment` (#333, made again as 20261230074358 behind the search table of #321) is the last one of FW Lite. The server has no new one. The next batch takes model version 11:

| Pair | Change |
| --- | --- |
| #288 and #308 | #288 has `claude/fix-merged-subsense-place` now, because without #308 subsenses lose their parent after a merge. Here #308's sense tree does that, so `MergeSync.PlaceSubsensesOfMerged` and its helpers are left out. All 56 tests stay (37 when it was first compared, the branch got more). Twelve expectations follow #308, with the reason in the test: a moved meaning stays below its parent and only gets another place there (10), a new meaning only becomes a subsense if it says so (1), siblings keep the order of FW Lite's list (1). Whichever is merged second has to do the same |
| #288 and #308, the order | **A fault found by those tests, no conflict shown.** The sync could move a meaning that stood between subsenses, instead of the subsenses. An older move from an offline device then changed the order of meanings that nobody had moved. `EntrySync.ReorderSenses` moves the subsenses now |
| #288 and #111 | #288 had an older copy of #111's code, in which a new part of speech gave a word in a text the wrong info. It has #111 itself now. Same code as here already |
| #143 and #308, #325 | What FieldWorks reorders while a word is deleted comes back in that order. The place for a moved meaning also leaves out the meaning itself (`movedId`), as #308 needs |
| #243 and #308 | A meaning that moves to another word: the words keep their form as in the newest #243, the parent as in #308 |
| #333 and #321 | The migration is made again behind the search table |
| #333, #334 and #321 | Both added a sign that custom fields are known. There is one now, `settled` |
| #347 and #351 | Both put the focus somewhere after a deletion. #347 stays: the next meaning or example, then the button to add one. The tests of both stay |
| #351 and #354 | Closing the comments gives the focus back. When a meaning's own button opened them, it is that button, new test |
| #346 and #333, #334 | A manager's default comes before the answer for the device, and where there is one nobody is asked. A default that was deleted doesn't count. Taken from the trial `claude/lab-first-start-default-view`, with its tests |
| #346 and #331, #327 | The hint for people without a dictionary stands in the new home page. "What's new" doesn't announce the question: only people who are new get it, and for them "What's new" is quiet |
| #327 and #354 | Starting a comment on a meaning is behind a flag, so "What's new" doesn't have it yet |
| #341 and #329 | Allomorphs aren't a field of the view. They are read-only when the view makes all fields of the word read-only, new test |
| #333 and the reviewed mark | **No conflict shown,** a test failed: every type of change has to say whether it can make a reviewed word old. A default view can't |
| #308 and the sena-3 test project | The change for a parent has its final name, also in the saved project (eight changes and the list of model version 8) |
| #308 and #243, #171 | Two tests of moving a meaning to another word expected a place in the list to make it a subsense. Only the sync says that now |
| #329 and #308's small faults | A word with allomorphs can't change between bound and unbound in the Classic view (final `claude/lab-small-faults`) |
| Lane 3's part and #308 | **No conflict shown.** The merge lost the line that counts the merges repeated in FieldWorks; three tests found it |
| #332 and #333, #334, #350, #351, #353, #354 | **No conflict shown** in the tests: new labels and dots follow the standard ("Manage views", "Start a conversation..."). The E2E helper for pictures looked for the old "Submit", which stopped three E2E tests of batch 24 |

**From lane 3's part, where these meet for the first time:**

| Pair | Change |
| --- | --- |
| #334 and #310 | The meaning index waits for the team's view, too, or it would show other names for a moment |
| #334 and #321 | A project shows its words when the custom fields are known as well. They came a moment later and pushed the meanings down |
| #340, #341 and #174, #203, #308, #133 | Variants, custom fields, subsenses and the morph type follow a read-only mark. What is being typed is saved when another view closes its field |
| #343 and #316, #298 | The buttons for special letters are also on the page for adding words and where a word to merge with is picked |
| #276 and Harmony PR 6 | A file that fails doesn't stop the uploads of the others: the app's own loop does as Harmony's (7858259d0) |
| #333 and #198 | The activity finds the entries that a default view belongs to (`EntryOwnership.cs`, 2d78ced13) |
| #202 and adding a meaning to an existing word (#96, #298) | It says which custom texts are left out (bf8d09b78) |
| #298 and #308 | The merge page numbers meanings as in the word, 1.1 below 1 (`MergeResult.svelte`, 42d693b1a) |
| #343 and #135, #204 | Only the middle of the new word dialog scrolls, so the row of letters goes below it (`NewEntryDialog.svelte`, a97970689) |
| #365 and #288 | A meaning typed for a word that was merged elsewhere becomes a new word: `#startOver` in `added-words.svelte.ts` asks `getMergedInto` first. #316 has the code and the test |
| #226 and #293 | Which word was renumbered comes from `GetEntriesChangedWith`, because a reaction gives the numbers (`CrdtEntryApi.cs`). #226 alone uses the number that it gave itself |
| #337 and #328 | A circumfix that FW Lite makes has its two parts, which are listed as its allomorphs. The sync checks don't expect circumfixes without parts any more |
| #338 and #168 | The links of variants are named like those of components |
| #351 and #133, #316 | A word that couldn't be saved stays a draft and is offered again |
| #352 and #192 | Results that are found in a definition are within reach of Tab |

**Also met here for the first time, tested, nothing to change:** restoring a deleted word with subsenses, custom fields and reversal links after FieldWorks changed it; the notice for lost access beside the text "Only on this device"; the trees of random merges with the order of #308; the default view with the reviewed mark, subsenses and the device's language; comments on a meaning that is deleted. **By reading only:** merging two circumfixes (FieldWorks' own merge moves the parts like other allomorphs, so there can be two equal ones); a view that makes one field read-only and restoring an older version of the word (a view only guards typing, not a restore); #344 and #348 (the newer commits only bring tests).

**Known limits:** merging two words whose single custom text is empty writes an empty element for it into the FieldWorks file ("Singular" in sena-3). That is FieldWorks' own merge, no text is lost, and the sync checks list it as a known failure. See also the first lines about older test projects. The newest #351 (dfe631baa, words that are saved one after another when saving is slow or fails) isn't in: it changes the same place as #133's drafts here, and needs its author.

**Added in the twenty-sixth batch** (lost words, photos and recordings on the page for adding words, adding words by going through a word list, a word that is saved whole or not at all, restored words with what others added meanwhile, faster links and review list, right-to-left text, photos and sound in the word list, histories of meanings, and what the second read of batch twenty-five found). **Read this first:** What the last batch says about older builds still holds. A new word is stored with the homograph number 0 now and gets its own in the replay. Every older build keeps that, where the batch before left the number out, and `develop` then stored a number that stayed wrong. Words of the last batch are read the same way (by reading only). **Model versions and migrations:** none. The next batch still takes model version 11. **Harmony:** two changes, for saving several writes in one transaction (#356) and for finding what refers to a word among a few types (#362).

| Pair | Change |
| --- | --- |
| #366 and #377 | **A fault, no conflict shown.** Both set the direction of a field. In rich text #377's `dir="auto"` won, so an English definition that starts with an Arabic word went to the right. The writing system decides now, and where it says nothing, the text. #377's test uses such fields. Whichever is merged second has to do the same |
| #350 and #382 | The add button is in the page now, so the room that #350 keeps for a floating one is taken out. Its test stays: the field that someone types in is in sight. With #382, #350 isn't needed any more |
| #293 and the rest | The cure without a new member. `LcmCrdt.Tests/OldBuild` compares what a build of `develop` makes of every change that it knows |
| #288 and #371 | A word or meaning that FieldWorks deleted stays when FW Lite moved something into it. On #288 now (d13828dd6, 28b036a8c), and merged up into #293, #298, #319, #342, #357 and #362, because #288 has its own way to keep such words. `KeptForMoves` of #371 is left out here for that |
| #308 and the sync | A restored subsense keeps its parent when both come into a new entry (ba600305d). So the replays have no known failure about subsenses left: the last one of lane 3's list is gone |
| #308 and #383, #370 | Many items in a row share the room between two others. The rule for subsenses puts the middle one first, #383 can't, because a parent comes before its subsenses. #383's number of following items isn't stored. Pictures choose their place while changes are replayed, so the right place is written after it with the existing change for reordering, when it differs (2c7ce22a8). An item whose next one is gone still goes directly behind the one before |
| #346 and the word list | The question for a view came after the first rows, and the list then stayed at those until somebody scrolled. It draws all rows now. The E2E tests with two devices had timed out on it |
| #143 and #168 | Variants are among what comes back to a restored word |
| #143 and #363 | A part that comes late to a restored word puts the word on the list to review again, new test |
| #356 and #168 | The update of a variant is saved whole, too |
| #356 and #351, #133 | Words wait in line while the last one is still being saved |
| #357 and #288 | Two branches had each put back the line that counts repeated merges. It counts once |
| #349, #355 and #191 | The word field keeps what a word list needs and its special letters. The row of letters is above the footer |
| #367 and #321 | A match in the cut part of a definition gets a line of its own |
| #366 and #251 | A right-to-left text stops before the audio button |
| #379 and #366, #367 | A right-to-left word is beside its photo and button in the list, new test on both sizes |
| #341 and #251, #191 | A word without any text can be written in a read-only view. Its recording stays as it is, and none can be added there |
| #316 and #349, #355 | The newest fix for lost words (a word that was never looked for is asked about at the next start) also works in a word list |
| #344, #264, #320 | The combined branch keeps its own versions of three tests, which cover more |

**By reading only:** #382 and #347 (after a deletion the focus finds the add button by its mark, which the big one on phones has too); special letters in a word that is written in a read-only view (#341, #191); #383 and restoring an order below a deleted parent (both only change which numbers are taken); #381 and #303 (labels only); #364 and #358 (the first only waits longer before a dialog closes itself); #305 and #379 (one names a recording's file, the other plays it).

**Known limits:** restoring a version of a meaning that puts more than 50 pictures between two others can still give two the same place. after deleting the last example, the focus is lost now and then on a slow machine (#347: its own test fails 5 of 8 times on batch twenty-five and 2 of 5 here when the machine is busy). folder or device syncs without Lexbox get no second chance to bring back late parts when the app is closed between the sync and the search. Two devices that restore and delete the same part without knowing of each other can bring it back, as before. A photo that is only on another device shows as an empty frame in the list until the word is opened. FieldWorks' own merge can still write an empty element for an empty custom text. A custom text that a restored version didn't have goes when somebody restores that version: the dialog shows it, and undo brings it back. Not in this batch, because they came at the end and conflict: the newest #198 (73e2bb730, the first row of a history) and #309 (86df86d9f, the place of the view options). #132 (230ccdb68) also came later.

**Added in the twenty-seventh batch** (a loss of meanings and examples that FW Lite moves into something FieldWorks deleted, from a sharing link into the app, mails about people waiting, fewer Tabs in the window for a new word, small faults of the try-outs, docs that match the app, merges from FieldWorks that older apps understand, and 100 more replays). **Read this first:** #385 stops a loss of data that `develop` has too. A meaning or example that FW Lite moved into a word or meaning that FieldWorks had already deleted vanished on both sides. Now it stays where FieldWorks has it. **Model versions, change types and migrations in FW Lite:** none, so the next batch still takes model version 11, and projects of the last batch open as they are. **On the server there is one migration** (`20261230130121_AddManagersMailedAtToProjectLinks`, #378): one new column. The sharing links stay switched off. **Harmony:** nothing new.

| Pair                          | Change                                                                                                                                                                                                                    |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| #385 and #256, #288           | A merge counts as a delete by whoever made it. A late move into a word that FieldWorks merged away follows the merge                                                                                                      |
| #385 and #308                 | Subsenses stay under their meaning when one of them, or the meaning, or both were moved late. New test                                                                                                                    |
| #385 and #371                 | #371 is for a move that arrives before the delete, #385 for one that arrives after it. Both are needed                                                                                                                    |
| #198 and #380                 | The first row in the history of a meaning says what it was made with                                                                                                                                                      |
| #309 and #162, #384           | The view options keep their corner beside the sort menu and the badges                                                                                                                                                    |
| #384 and #162, #225           | A chosen filter uses the words of the view, also above the list                                                                                                                                                           |
| #386 and many tests           | The demo project hides affixes in the FieldWorks Lite view, as the backend does. Tests of affixes ask for all morph types first                                                                                           |
| #387 and the fields of a view | "Display as" comes after the meaning if the view shows it, and is there only once. A word that only has a "Display as" can be added                                                                                       |
| #387 and #273                 | The message for an empty window names both fields again, also where a meaning goes to an existing word                                                                                                                    |
| #388 and #328                 | The other lexeme form is kept as an allomorph in FieldWorks projects, and the page says so. The line that asks for the allomorph feature stays                                                                            |
| #388 and #360                 | Notifications stay above the buttons for merging, and beside the menu elsewhere                                                                                                                                           |
| #388 and its own merge        | **A fault, no conflict shown.** Merging the branch itself after lane 3's copy put the two lines that place notifications in twice, which Svelte refuses. Taken out                                                        |
| #372 and comments, plugins    | Opening another project from a link asks first when a text isn't saved yet                                                                                                                                                |
| #389 and #256, #288           | Merges made in FieldWorks reach FW Lite as moves and a delete again, which older apps understand, until the server sets `FwLiteProjectSync__RepeatFieldWorksMergesInCrdt`. The test fixtures and the simulator turn it on |
| #133 and #347                 | An example is deleted even when the word was refreshed while the question was open. The combined branch keeps #347's version, which also moves the focus. #133's own test is in as well                                   |
| #132 and `claude/lab-replays` | The replays of the combined branch keep their own, longer list of known failures. All of #132's changes are in it                                                                                                         |
| Docs and labels               | A unit test checks that labels quoted in the docs exist in the app. It passes with the new labels of #384, #387 and #388                                                                                                  |

**By reading only:** #372 and words typed on the page for adding words (they are kept as drafts, so the link doesn't ask about them).

**Known limits:** those of #385: the move is undone, and changes that FW Lite made to the meaning since the last sync are lost with it, but stay in the history. If FW Lite also deleted the old place, the meaning is lost as before. Those of batch twenty-six still hold, except that the newest #132, #198 and #309 are in now. With #389's setting off, as it is by default, a merge made in FieldWorks can't be undone in FW Lite, and comments on the merged word, and what FW Lite wrote in it since the last sync, are deleted with it. #389 was still being read by an independent agent when it came in; it is the last merge, on its own.

**Added in the twenty-eighth batch** (what somebody else wrote is no longer overwritten in tasks and on the page for adding words, references of variants that FieldWorks keeps, links to meanings that moved while a word was deleted, the order of pictures, typing on while a word is being saved, unsaved recordings that survive a stopped app, and right-to-left texts in more places). **Read this first:** #167 and #373 stop a loss of data: in a task, and on the page for adding words, a text replaced the one that somebody else had written in the same field meanwhile, without a sign. `develop` has the fault in tasks too. **#284 changes what the sync leaves in FieldWorks:** when the main word of a variant is deleted, the variant's reference stays in FieldWorks with its type and comment, as FieldWorks itself leaves it (before, both were lost), and a link that comes back fills it again. One that says nothing is still deleted. **Model versions, change types and migrations:** none, in FW Lite and on the server, so the next batch still takes model version 11, and projects of the last batch open as they are. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #373 and #349 | **Two solutions met.** #349 lets a removed word stay removed when the app is closed, #373 keeps a word that somebody else added to. A removed word that stays in the dictionary comes back into the list, and a part of it that wasn't saved yet is saved after all. Text of its own that was sent, but whose answer got lost, no longer counts as somebody else's; that is only here, not on #349 or #373. Two new tests |
| #167 and #185 | One solution, in #167, for tasks: the open word follows the dictionary, and a text that was typed is compared when it is saved. An answer that is older than the own save is read again, which was a loss found here. #185 has the first fix since d3adad45b, and still lacks the last three commits of #167 (up to dfce1c201) |
| #167 and the row of special letters, the recordings and the count in tasks | The popup keeps all of them. By reading only: a letter from the row counts as typing in every field that a task shows it for |
| #185 and the wording of labels (#363) | "Download picture" in the message about a photo whose meaning was deleted is written as in the dialog, so there is one text to translate |
| #284 and #143 | A meaning moves into another word, which is deleted and restored. The variant's link comes back to the meaning, and fills the same reference in FieldWorks. New test, with and without a sync after the move |
| #284 and #256, #288 | Undoing a merge leaves no empty reference behind |
| #143 and #308, variants | The link to a meaning that was moved while one of the two words was deleted comes back, for components and variants |
| #260 and #370 | One rule for the author of a position: it is never one that is taken, and an item goes directly beside the neighbour that is left. What is replayed picks as before, so older apps agree. All small histories of pictures are checked |
| #366 and #380, #288 | Histories, the list of reviews and the merge screens use the direction of the writing system, also for a text that starts with a word in another script |
| #390 and #133, #167 | What is typed while a new word is being saved is saved with the autosave, also after the dialog is closed |
| #390 and #273, #298 | The same for a meaning that is added to an existing word, also beside the merge screens |
| #251 and #185 | A recording that isn't saved is kept on the device, by its field. After a restart the app says so, and the same field offers it again |
| #361, #379 and #386 | Their tests fit the demo project, which ranks and filters like the backend now |
| #389 and its reader's tests | Two commits with tests only: what FW Lite merged or moved while the setting is off |
| CI | The tests of the FieldWorks sync are a job of their own, and the check for texts that weren't extracted runs again |

**Known limits:** a picture that is put between two that already share a position can land behind them. Nothing else moves. A solution, which writes the positions of the neighbours too, is on `claude/lab-room-between-equal-pictures` and not in here. More than 50 pictures added below a deleted meaning can come back in another order. When a complex form loses its last type and component, an empty reference can stay in FieldWorks, as before. When both sides write the same field at the same time, the one that syncs later wins, as before: a task only knows what has arrived. A recording that isn't saved is kept for 30 days and up to 20 MB. #391 (texts typed in a word that FieldWorks merged) isn't in, because nobody else has read it yet. Those of batch twenty-seven still hold.

**Added in the twenty-ninth batch** (a save that is refused when somebody else changed the same text, what was typed in a word that FieldWorks merges away, meanings that a phone moved into a deleted word, typing on while a dialog closes, a user guide link, semantic domains in the preview, and larger system text). **Read this first:** #399 closes the gap between the last look and the save in tasks, on the page for adding words and in the dialogs. The open word in Browse still keeps the own text (#277), and #185 says so. **#391 changes what the sync writes when somebody merged words in FieldWorks** while the setting for merges is off, which is the default: what was typed in the merged word goes along. **Model versions, change types and migrations:** none, in FW Lite and on the server, so the next batch still takes model version 11, and projects of the last batch open as they are. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and #391 | A task is open while the sync brings what others typed in the merged word. The save in the word that stays is refused and both texts stay, a text that starts from the joined one is saved, a removed word stays when it got more, and nothing brings the merged word back. New tests, with the setting on and off |
| #399 and moved meanings (#143, #385) | **Fault found here:** a save that must not replace anything did replace a newer text when the meaning was in another word by now. Fixed here and on #399 (0183588aa), with a test for both kinds of project. FieldWorks projects refused it already |
| #385 and #391 | They change the same step of the sync. #391 now starts from what #385 leaves. New test: a late move into a deleted word, whose old word FieldWorks merges at the same time |
| #399 and #251 | A recording that is taken up again keeps its id, so a full device doesn't lose it. The test of that is here now |
| #390, #392 and "Add and start another" | The last word opens with the focus on the word as a whole, so letters typed on don't change it. A meaning that was added gets it on the row of its gloss |
| #390 and Browse | The last word is still open when Browse is opened again, so a test of #390 takes one step less here |
| #400 and #392 | The dialog for a new meaning or example keeps what was typed when the word leaves the screen, e.g. when a tablet is turned |
| #393 and the menus of words and projects | Holding opens only the menu, also in the list with photos and sounds |
| #394 and #310, #316, #298 | The link opens the page about the meaning index, adding words, merging and activity too |
| #395 and #298 | The preview of a merge shows semantic domains too |
| #396 and #316, #298 | The test with the largest text also covers adding words, possible duplicates and the merge screens |
| #293 | A word without a headword doesn't get its old homograph number back in FieldWorks. A merge of its own (2765df506), so it can be taken out alone |
| CI | A job of its own for the LcmCrdt tests, eight parts for WebKit, and the times of the .NET tests are kept |

**Known limits:** what a phone that was offline sends for a word after its merge has arrived is lost, and so are comments on a merged word and new links to it (#391, setting off). A save that arrives by sync after the own one still wins by its time. An example that was moved alone into another word isn't compared by #399; found by reading, not tried. Those of batch twenty-eight still hold.

**Added in the thirtieth batch** (search and filters by more fields, a new order of the results, the list by gloss with notes, text typed in a word that somebody else deleted, and 120 more replays of FieldWorks history). **Read this first:** #398 searches the notes of words, so the search table gets one more column. **One new migration**, `20261230212754_AddNotesToEntrySearchTable`, the last one: opening a project the first time empties and refills the search table. With the 1,462 words of sena-3 that took 7 seconds from the last batch and 19 from `develop`, on a busy machine. **#125 changes the order of "Best match"** for everybody: after the matches in the word come its other forms, then glosses, with an exact gloss first, then definitions, then the rest. **Model versions and change types:** none new, so the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #398 and #298 | After a merge a search in notes finds the word that stays, and after an undo the two words as before. New test, which also asks the filter by note (#397) and the list by gloss, and compares with a rebuilt index |
| #398 and #143 | The note of a deleted word isn't found, and is found again once the word is restored. New test |
| #397, #398 and #399 | A note that was refused because somebody else changed it isn't found, the other one is. New test |
| #398 and the list by gloss | That list has a search of its own, which now looks in notes too: every meaning of the word is listed. Test for both kinds of project, and for the filter by one field |
| #398, #321 and #192 | **Gap found here:** the check that the index is current after random edits compared neither notes nor custom fields, so it passed with a planted mistake that skips changes of a note. It compares both now and fails with that mistake. The index itself was right. Not on the branches of #192, #321 and #398 yet. An app from before this batch leaves the new column empty, and the next opening here fills the table again |
| #397 and #162, #321 | The new fields stand in the same filter as "Is empty" and the custom fields, also with the largest text and on a phone |
| #125 and #386 | The demo project sorts results like the backend |
| #396 and #162 | The title of an open word stays readable with large text beside the buttons for the next and previous word |
| #298 and #277 | What was typed in a word that somebody else deleted is no longer dropped without a word when the page closes: the app says that it isn't saved. Whether a missing word was merged is asked again after a lost connection |
| #298 and reversal entries | Beside "Undo merge" the app says that reversal entries keep the other meaning when two meanings were joined. The guide here leaves out "Undo merge", so it doesn't say it; the guide on #298 does |
| #395 and #156 | The preview shows semantic domains under their new name |
| #399 and #391 | Examples that moved into another word are compared too, and nothing is saved in a word that was deleted. From the second reader of batch twenty-nine |
| #401 and #162 | No error message when a list is left while it scrolls. The test of a slow step to the next word picks its row by name now, because the list may scroll by itself just before the click |
| #132 and the replays | One list of known failures with the entries of both, for 91 commits. A second Claude judged the new ones; no person did |

**Known limits:** "Is empty in an example" doesn't list words without examples. The note about reversal entries only shows when merges are switched on. Those of batch twenty-nine still hold, apart from the example that was moved alone.

**Added in the thirty-first batch** (what happens when two people change the same text, unsaved work kept apart by user, the order of words that look the same, and FieldWorks merges as FwHeadless ships them). **Read this first:** the sync doesn't repeat merges made in FieldWorks unless a setting says so, and the sync checks now run that way too. In a picture's caption the text of the other person now stays, where the own one replaced it before without a word. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and all wrappers | A save has to say whether it may replace a newer text. A wrapper that forgets it doesn't compile. The backend and the viewer compare by the same 56 cases |
| #167, #251 and #374 | Text, words and recordings that aren't saved yet stay with the user who made them. Before a project is deleted from the device, the question says when some are left, and they go with it |
| #167 and #225 | **Fault found here:** when only the rest of a project's files couldn't be deleted, its unsaved texts stayed and turned up in the next copy. What another open window keeps goes too |
| #303 and #185 | **Fault:** a text that somebody else changed in the custom field being typed in was replaced without a word. The note with that text now shows there too |
| #167 | **Fault:** the same for a picture's caption while its dialog is open. Their caption stays, and the own one is shown to copy |
| #157 | **Fault:** the same for the new name of a part of speech. Their name stays, and the own one is shown to copy |
| #336 | **Fault:** a plugin's change replaced what somebody else had written while the user was asked. It is refused now |
| #298 and #399 | Text typed in a word that was merged away is shown to copy when the word is left, instead of being called deleted or dropped. From the reader of batch thirty |
| #125, #397 and #398 | Words that look the same and match by a gloss come in the order of their morph types, as in FieldWorks projects. The filter "Equals" finds an example by each of its translations |
| #396 and #354 | On a low screen the drafts and conversations stay reachable below a new comment |
| #143 and the merge setting | The sync brings back what was moved into a restored word, instead of deleting it in FieldWorks. A link that went with an earlier delete is found, and what can't come back isn't looked for again in every sync |
| Random merges | One test keeps both options: merges not repeated, and parts that FW Lite moves |

**Known limits:** The code of a plugin and a custom view are still replaced by the later save, and nothing is said. Who signs in as somebody else inside an open project counts as the user before until it is opened again. An edit that waits for a lost connection isn't kept apart by user. Undoing a merge on a device that doesn't have FieldWorks' newer text yet replaces that text. Those of batch thirty still hold.

**Added in the thirty-second batch** (restoring a deleted meaning or example, one edit at a time in FieldWorks projects, and saves that say what they replaced). **Read this first:** whoever saves still wins, but the text of the other person is now shown to copy, also when only the save found it. In a FieldWorks project the comparison and the save are one step, so nobody can change the word in between. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #399 and #408 | **Met here for the first time:** comparing and saving happen in one edit of a FieldWorks project. A refusal ends that edit, so the second save can't wait for the first. New test: four windows save over each other's text 100 times, and each text is either the last one or named to whoever replaced it |
| #399 and #185 | What only the save finds in the open word is shown below its field, and as a message when the field is gone or another word is open. The condition of a save is an entry now, not yes or no: the state that may be replaced |
| #399 and #406 | Who deletes a meaning in which somebody else wrote a moment before gets both messages: their text to copy, and **Restore**. New test at 1280 and 390 pixels |
| #408, #409 and #410 | Edits, saves and closing of a FieldWorks project wait for each other, and reading waits for the edit that is running. The local web API saves before it answers |
| #410 and #228 | An edit through the local web API whose word is deleted while it waits is answered with "not found" |
| #296 and #408 | An id is checked in the edit that creates the object, so only one of two at the same moment gets it |
| #406 and #143 | The search for restored words covers restored meanings, follows merges and knows a meaning as an end of its link. **A test didn't compile after the merge without a conflict:** it used the old name of that search. New test: a restored meaning gets back a late link from a word that was merged, before or after |
| #406 and #298, #273 | One message at a time offers to take back a deletion, a merge or an added meaning. It goes after half a minute if the same can be done elsewhere |
| #308 and #370 | When FieldWorks changed the tree of meanings, the sync only compares meanings with the same parent. So a new parent doesn't undo a move in FW Lite |
| #309 and the pictures | An own picture, and text typed while it is saved, isn't taken for somebody else's change |
| #413 and #302, #380 | Activity and the history name things in the project's first writing system |
| #414 | A recording or picture that its device hasn't sent yet says so instead of "File not found" |
| Both sides on one word | **Two rules met here.** The order of meanings is judged among those with the same parent, as FieldWorks keeps it. Where neither side saw the other's move, both moves have to be there. A subsense that isn't behind its parent is still judged by the whole list |

**Known limits:** When the page closes or the connection breaks before the answer, the own text is saved, but nobody is told what it replaced. In a CRDT project that text is in the history, in a FieldWorks project nowhere. A change that arrives with a later sync isn't compared. Single items of a FieldWorks project, such as one picture, are still read without waiting for an edit. A meaning deleted in a FieldWorks project can't be restored here. Those of batch thirty-one still hold.

**Added in the thirty-third batch** (what somebody writes in a word that was merged meanwhile, screen readers and keyboards, photos that are still used, search by allomorphs, and whose edit waits). **Read this first:** the app now writes by itself in one case. If somebody wrote in a word while somebody else merged it, the writer's app puts that text into the other word after the sync, as an ordinary edit, and says so. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #407 and #298, #417 | **Three places can speak about text in a merged word.** Saved before the merge arrived: the app takes it along and the message says where it is. Only typed: the page of the merged word shows it to copy, and "Undo merge" saves it. The page was closed before that could be read: the next one says it. New test in the browser with both at once: each text is named once |
| #417 and #399 | An edit that is redone after a lost connection and then refused leaves its message to the next page too, also while the page closes. **Fault found here:** that message went with the page. The random histories now also close the page like a browser does, and 360,000 of them lost nothing |
| #167 and #399 | An edit that waits for the connection belongs to the user who made it. **Fault found here:** in an open page, what a second user typed joined the waiting edit of the first |
| #399 and plugins | **Fault found here:** the second change of the same text in one batch of a plugin was refused because of the first. The last one wins again, and somebody else's change between them is still refused |
| #167 and deleted projects | **Fault found here:** closing the window during a deletion could leave unsaved words and recordings for a new copy of the project. The deletion is noted first, and finished by whoever lists the projects next |
| #407 and #167 | Both work in a sync: who is signed in is announced before it, texts are taken along after it |
| #407 and #415 | A recording that is taken along is a new use, so its file stays |
| #412 and all lists | The word list is a grid for screen readers now, no longer a table. No test, picture or script looks for the table any more |
| #412 and #416 | The notice about an allomorph in New word stands in the list that screen readers now know as one; their tests pass together |
| #415 and links from FieldWorks | Links from FieldWorks have no id, so looking for used files doesn't read it. Without missing files a sync doesn't go through all words any more |
| #251 and #412, #403 | A recording is only removed after a question, and the focus goes back to its field |
| #144, #406 and #399 | Each deleted word keeps its own **Restore** in a FieldWorks project, where nothing else can bring it back |

**Known limits:** An edit waits only in this tab. Who works without signing in on a project that somebody else synced last writes as that person, as before. If the connection breaks then, they leave the project, sign in as themselves and close the tab, that waiting edit is gone. If the answer to a save is lost, the text was stored and the word is merged before the page is back, the page calls the text not saved although it was taken along. Those of batch thirty-two still hold.

batch thirty-four: `claude/lab-replays-3` (the replays of all 521 commits of a public sample project, judged, with #420 and the newest #200), lane 2's part (the user guide matched to the app, examples without a sentence, #288, #418, #318, a check of whole projects, and newer commits of #144, #302, #380, #406, #412, #372 and others), and lane 3's #419. No migration, no model version, no change type. **Final state:** e0e22f30a on `claude/lab-batch34`. **Who read what:** one agent read #420, the newest commit of #200 and the changed checks of the replays. 2 faults, both fixed on their pull requests with tests that failed before, a third in passing (an empty font), and 1 check that had become looser. 2 planted faults, both noticed now; one of them went unnoticed before. Lane 2's part has its reviews in its own records, and another agent reads what is new in it now, for batch thirty-five. **Read by nobody but their author:** those fixes and the merges made here. **Merged by hand:** the message about replaced texts (#419, one version left), and nothing else that matters. **Replayed on this code:** 48 commits, the 20 judged ones and 28 others, all green with the list as it is; the commit with a merge passed in its own two tests. **Run here:** the .NET tests of what changed (1,526, and 78 of the checks), about 700 browser tests in Chromium, 2,433 of 2,434 unit tests of the viewer (the other one, `duplicate-sets`, ran over its 5 seconds under load and passes alone), and the check for model changes. **First CI run, on b0a8c63a4:** API, UI, Harmony and the kind run green, FwLite 53006728390 red. The causes: labels that changed on purpose while two tests looked for the old ones (#162 "Word A-Z", #332 "Search"); a test that pressed "Delete" before the dialog had taken the focus (both ways it failed were made to happen on purpose); a kind of finding that was counted as a kind of edit (3e671efad); and the whole-project check, which didn't know of #420. **No product fault behind any of them:** the test sets another font, and the file gets that font as its default and changes nowhere else. The check with that expectation passes on `claude/lab-whole-project-with-fonts` (e026c3236), a new check of the font stays in the batch, and the rest went out with befd05d76, with the two CombinedMeanings tests that wait for Tim. **One product fault found on the way:** on a slow device the box for the word took the focus from the meaning (#355, 6237db31d). `claude/lab-tryout34` is in and read: one message for a merged word, tested. **Not in:** `claude/lab-reader34-lane2` and its changes to #407, for batch thirty-five. **Run on the last state:** 134 browser tests in Chromium and WebKit (add-words, start-view, word-list-keyboard, task-changed-elsewhere), 89 sync checks, svelte-check. **CI started on e0e22f30a, not awaited:** FwLite 53024941073, API 53024943548, UI 53024946049, everything with kind 53024948456; Harmony not again, nothing changed there. The LcmCrdt tests are two jobs now. The WebKit test `restore-entry` (line 307, #144) can run into its time limit; lane 2 has split it, for batch thirty-five.

batch thirty-five: `claude/lab-small-screens-34` (small screens and keyboards, #422, a photo without a word that waits for its word), lane 2's `claude/lab-reader35-lane2` (#407's late texts after a first upload, #421 with Svelte 5.63.0, and newer commits of #144, #190, #298, #302, #380 and #406), and the fixes of a second reader. No migration, no model version, no change type. **Final state:** 3ef316763 on `claude/lab-batch35`. **Who read what:** one agent read `claude/lab-small-screens-34`: the photos that wait for a word, the counting of a task, the wait before a text is named, the letters, the history after "Undo merge", the comparing by words and the scrolling. 4 faults, all fixed on their pull requests with tests that failed before: a word taken over by two windows (#355 4da0190c2, #374 0616b1aaa); a photo used for the word of somebody else who signed in on the open page, and a thrown away photo that came back (#349 a58a543b9, #375 41eab33bc; their newest commits are a3075ceff and 1e0bdf90c); Enter typed a letter after a click into the text (#343 17ce3050e). A new random test of whole histories of a word list found the first three: many visits, two windows, two people, a lost connection, the bin, lists that are closed or replaced. 19,000 histories without a loss after the fixes, 300 run with the tests. **Planted faults:** 10 that change something. 7 were noticed, 3 were not (a window that lets go of its words too early, and twice the count that isn't told of a text given up), and those have tests now. 2 more change nothing that people could meet. **Merged by hand:** three places in `added-words.svelte.ts` between the branches of the page for adding words; lane 2's part came in without a conflict, and no line of either side was lost, the small fixes on lane 2's code included. The filter for Svelte's warnings hides four codes, all about old syntax; every other warning is shown. **Read by nobody but their author:** the four fixes and the tests of this batch. The last fixes of #407, #190, #144 and #298 are with lane 2's next reader; what that finds comes with batch thirty-six. **Run here, with Svelte 5.63.0:** the whole unit suite of the viewer (2,484), svelte-check, eslint, 323 LcmCrdt tests around merging and filters, 15 sync and 8 FieldWorks tests, all projects build, the generated types are fresh, no change of the model. 439 browser tests in Chromium (drafts, saving, notes about replaced text, focus, special letters, tasks, merging and restoring, adding words); three of them failed in that run and pass alone, two because a build reloaded the page and one at its time limit under load. 211 in WebKit (209 passed, 1 is skipped there, 1 red) of the page for adding words, the list, letters, drafts, unsaved edits and the phone keyboard; the red one passed 12 times alone and showed that the test typed before the page had made room, which is cured in the test. A second set (typing with formats, new words, variants, filters and others) didn't run here, only on lane 2's CI. **Lane 2's own CI on 87def3f4e was green in all three workflows**, with every browser test in Chromium and WebKit on the new Svelte. **CI on a3b943544:** API and UI green, everything with kind 53048048534 was still running, and FwLite 53048040904 is red in two of eleven browser jobs. The cause: two of the eight random histories of adding words in the browser took a saved photo that waits for its word for something that was not saved. They were red every time, also here, where they were first put down to load. Only the test was wrong: it was not changed along with the feature. Cured on #349, #375 and here. **CI started on 3ef316763, not awaited:** FwLite 53052342315. It differs from a3b943544 only in two browser test files, so the other three were not started again. Harmony not, nothing changed there. **Known and left:** history 22 of the same test, which CI doesn't run, can be red: a text that was typed with only one Enter is back in its field after a reload, as intended, and the test expects it in the dictionary. Nothing is lost.

batch thirty-six: the page for adding words compared with a design made before reading it (`claude/lab-addwords-design`) and its reader's fixes, tasks and letters on a phone and somebody else who signs in on the open page (`claude/lab-small36`), drafts that survive a killed app (`claude/lab-durable-drafts`, #427), faults found with a big project (`claude/lab-bigproject`, #425 and #426), and lane 2's `claude/lab-open-faults` at a1bfbc4c4, without its 46aa4e08c. **No migration, no model version, no change type.** Edits whose creation is missing are stored and left out now, where a sync stopped before. **Final state:** 51797611e on `claude/lab-batch36`. **Who read what:** the page for adding words was read by a second agent at 496012377: one fault, fixed with a test on #316 and #373. A word that was removed before the dictionary answered came back at the next start, when the field still had its text. 12 planted bugs: 7 noticed, and the missed ones that people could meet have tests now. The drafts were read by a second agent at 0275349d9: 2 faults, fixed: the age counted for a whole list of drafts, and a meaning or example that was brought back didn't say so. Five planted bugs that nobody noticed have tests now. The big project's fixes were read by a second agent at e52ca55bc: 3 faults around them, fixed: a second running app replaced a project that the first one was still getting, an import from FieldWorks was listed before it was complete, and an empty project left by an older version stayed empty. 11 planted bugs, one of them (two apps within microseconds) still has no test. **Read by nobody but their author:** the last fixes of each of these readers, what happens when somebody else signs in on the open page (#374 and up, #355, #349), and the two fixes for phones (#343, #412). Lane 2's part was read by a second agent of lane 2. **Two solutions of one fault met twice:** drafts on phones, where the copy in IndexedDB stays and 46aa4e08c goes, because Chromium writes the local storage up to a minute late and those drafts would never end; and hiding a project until it is complete, where one of two equal cures stays with the tests of both. **The big project:** 25,030 words, 500 pictures, 628 recordings and 9,291 commits, made up. The update from `develop` takes 38 to 49 seconds, and killed five times it starts again and ends with the same tables. Long typing during syncs, adding words, 500 edits offline on each of two devices in the same words, and 1,500 edits in FieldWorks: both devices, the stand-in for the server, a replay and the FieldWorks file were the same after each. Known difference: FieldWorks has its own order for complex form types and morph types. **Random histories of adding words:** 16,000 visits for the design, 9,000 for the reader and 6,000 with a second user on the same page, no loss in the final code. **Random histories of drafts:** 60 with up to 3 windows, 2 users and 117 kills, no loss. **Run here:** 184 of 185 browser tests around drafts in Chromium; the red one, a button not scrolled into view, was the cold server: 100 of 100 later, with and without the change. 177 of 180 of tasks, letters and adding words; the three were the first ones on a cold server and pass alone. **Not tried:** a real phone, Windows, and the text shown while a project comes from a folder.

batch thirty-seven, all from lane 2, on top of batch thirty-six: what a merge stores (`claude/lab-merge-records-seen`, with two readers), a large dictionary (`claude/lab-large-dictionary`, #430) and its reader (`claude/lab-reader40-lane2`), corrections of the texts (`claude/lab-texts-36`), an hour of work on two devices (`claude/lab-hour-41`, #428 and #429), and `claude/lab-guard43` (#432). Lane 1 added the cures of two red tests. **One migration** (`20270101050000_AddRowsOfEntrySearchTable`, local to a device), **no model version, no change type, but a new member in two change types of merging:** see "Test projects made with earlier builds" under the newest changes. **Final state:** 192651811 on `claude/lab-batch36-lane2`, which `claude/everything` is at. **Who read what:** the stored form of a merge was designed before its code (commit ids, not Harmony's sync state and not the texts), then attacked by a second agent, who found that a text could be hidden for good and that one could come back through a chain of merges; both are fixed on #288 and #407. A third agent read the result and found two more: commits that the author's app couldn't read were named as seen, and a late edit whose writing failed wasn't tried again. The speed was read by another agent: the index in the first version would have failed on a strict SQLite, so a table took its place. **Read by nobody but their author:** that table, the stops at a repeat, the texts, #428, #429, #432, the last cure of drafts in WebKit (f331fd9b5), and the constant for late edits (ffde53f9c). **Planted bugs:** 8 in the record of what was seen, 5 in the fixes of its second agent, one of them missed and covered by a test now, and 6 in the speed, all found. **All 7,036 small histories of merging** ran again on the final form: 2,120 texts that had to stay stayed, none was lost. 144 random histories with new seeds: none lost, and all devices and a rebuild agree. A merge after 5,000 edits stores about 195 kB and took 62 to 556 ms. **With 40,000 words,** before and after: the history of a word 262 and 12 ms, comparing all words 6.4 and 0.9 s, a save 32 and 12 ms, the end of the list 169 and 117 ms. The data of both were the same. **The hour:** two devices, 30,030 words, a stand-in for Lexbox and FieldWorks. Both devices and the server were the same, and FieldWorks too, except for 5 media files that the stand-in itself had lost. Every missing text has its reason: 60 were in something that was deleted, 6 were typed over at the same time by the other, 10 were being typed when the app was killed. **Not tried:** a real phone, a full device, a connection lost during a first download, and what screen readers say with the new texts. The screenshots of the guide still have old words.

**Added in the thirty-eighth batch** (what is kept of a word that FW Lite deletes while FieldWorks takes something out of it, and tests that notice new kinds of data nobody thought of). **No migration, no model version, no change type, and nothing that is stored changed:** the next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #385 and lane 2's rescue of meanings | FieldWorks moves a meaning or example out of a word, and FW Lite deletes that word. The meaning was kept before, but not what FW Lite had changed in it: texts, semantic domains, pictures with their captions, translations, examples and custom texts are kept now. Where both changed the same, FieldWorks wins |
| #385, second reading | **Faults found here:** an example that FW Lite had moved away was gone on both sides or had its old text, a picture that FieldWorks moved lost its caption, and the order of pictures and examples was lost. What FW Lite moved on after the delete is kept too |
| #257 and the sync | **Fault found here:** when a project couldn't be updated for a new version of the app, it synced all the same. A note typed in a word that had been merged meanwhile was then taken for sent, and hidden for good. Such a project doesn't sync, and the next start tries the update again |
| Every merge and new kinds of data | A test fails when somebody adds a text, a list or a kind of object that merging doesn't know |
| Restoring a part and the FAQ | The guide says where a restored meaning or example is when the place it was moved to is deleted too |
| #331 and every new project | The unfinished import is looked at after every step, not every 5 ms |
| The long tests and CI | Restores with a real older app, all pairs of edits, random merges and the large project run on request (`suite: long` of Fork FwLite) |
| Chorus and the sync checks | What Chorus loses between two FieldWorks users too is known by its exact text, and checked with two of them. So it isn't taken for a fault of the sync, and anything else still is |

**Known limits:** What FW Lite moves after it deleted the word stays where FieldWorks has it, nothing is lost. A picture that FieldWorks took out alone keeps its old caption. When both sides changed the order of pictures or examples, one of the two orders wins. Chorus can put a meaning into two words when one person moves it while another edits it. A citation form typed in a word that FW Lite merged meanwhile isn't taken along by the sync with FieldWorks (#288, its cure comes in the next batch). Those of batch thirty-seven still hold.

**Added in the thirty-ninth batch** (citation forms that somebody types in a word while the other side merges it, and a second reading of what is kept of deleted words). **No migration, no model version, no change type, and nothing that is stored changed:** the next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #288 and the sync | **Cured:** a citation form that one side typed in a word which the other side merged meanwhile was lost. It goes along now: it fills an empty one, and comes after another one, as in FieldWorks' own merge and as between two devices of FW Lite (#407). All 68 cases of who typed, who merged and what was there before are tests |
| #385, third reading | No fault in the code. Tests for what the planted bugs got past: what FW Lite deleted stays deleted wherever FieldWorks moves it, before or after that, and also when somebody in FW Lite moved it on after the delete |
| #385 and #123 | What is moved out of a word keeps its examples when the word is deleted after that in the same sync |
| #385 and a killed sync | A meaning that FW Lite moves back and deletes stays deleted, wherever the real sync was killed before (22 places) |

**Known limits:** When a sync was killed and FieldWorks' data is the same as after a second move, the sync takes it for one, and keeps the part. Those of batch thirty-eight still hold, except the one about citation forms.

**The sync checks have far fewer known failures now.** Gone: homograph numbers that drift between the two sides (seven replays and an edit, #3246), copies of publications and semantic domains that were out of date after an edit or an upgrade (24 upgrade scenarios), and publications of deleted ones that stayed on words. Two are new, both about FieldWorks projects whose own homograph numbers are wrong (0 twice, or with gaps, as Send/Receive can leave them): the sync now corrects them in FieldWorks at once, as liblcm does. In the checks, a homograph number that differs from the edit isn't a lost edit any more, and an exact copy of a domain's description that the rebuild takes off a meaning isn't a loss.

**For the reversal entries nothing changed:** a merge in FW Lite doesn't touch them. FieldWorks repoints its own when the sync repeats the merge, and the sync takes that over.

**Found here, now on #293 and #298 too:** `RandomHomographSyncTests` expected that a word which FW Lite renames and renames back keeps its place; it goes behind the others. The test uses random ids, so it failed rarely.

**A link to a meaning that moved into the linking word** has the same word at both ends. Then Activity had two buttons with one key, which Svelte refuses, and the change could not be opened. `oncePerEntry` and one `Distinct` solve it, now on #285, #298 and here, with tests that failed first: the preview itself in Storybook, and `LoadChangeContext`. In FW Lite only a sync with FieldWorks can move a meaning that way: a merge drops such a link.

**Merging and swapped lexeme forms, fixed after the batch:** when FieldWorks swapped a word's lexeme form and FW Lite undid a merge that had changed its headword, the former form, now an allomorph, got the text of the new one, or kept what the merge had chosen. It happened when the author of the merge hadn't seen the swap, or when the merge chose the text that the swapped form has. A sync with FieldWorks between the merge and the undo didn't prevent it. `GetEntryChanges` returns merges and undos as a whole now, and `LexemeFormHistory` gives each form back what the merge took from it. An undo leaves a form alone that somebody corrected since.

**Homograph numbers in FieldWorks at the first sync:** measured on sena-3, 1,462 words, 108 of them homographs. The upgrade itself changes no number, neither there nor in FW Lite, and not when the numbers are wrong on both sides either: such words are corrected when one of them changes. Only groups whose numbers changed in FieldWorks since the last sync and are wrong there are corrected at once, and only once: in the worst case, all 108 set to 0 or with gaps, that is 108 changed words in one Send/Receive, with doubles 63. The next sync changes nothing. A FieldWorks user sees other small numbers behind these headwords. **Fixed:** with the same number on several words the sync took a random order. Now they keep the one that FW Lite knows (also on #293 and #298).

**Known limits of custom texts, two devices:** when two devices write in the same custom text without knowing of each other, and one of them merges, the later text wins, as for notes and glosses. The other one is only in the history, and on the merged word after an undo. The sync with FieldWorks brings the text along only where the merge wrote none. It doesn't look at words that are newer than its last run. When both sides add to the same text of a word that FieldWorks then merges, both texts are kept whole, so what they share is there twice.

**Known limit of restoring:** a word is restored with everything it had. If another word was merged into it, brought back and deleted again, an example of that one (by the same rule also a meaning) can stay with the word that is restored first.


**Known limits of merging with custom fields:** a merge doesn't say that a custom date or list value of the merged word is lost, because FW Lite doesn't read those. In a FieldWorks project opened directly it doesn't read custom texts either, so FieldWorks joins them and the page doesn't show it.

**Killed at every step.** New scenarios in the sync simulator (`KilledMergeScenarios`, `FaultScenarios`) with the real Send/Receive: both sides merged words, changed custom texts and glosses, and two recordings have no file on the server. The server is killed at 7 steps of the sync, each with and without new edits of the same words afterwards, and at 6 steps inside of a Send/Receive, after a merge and after a failed one. Nothing was lost or doubled, and all devices, the server, a new device and a full replay agree. The simulator's checks know a custom text now.

**A limit that they found, not ours:** a word that was merged comes back, with its meanings twice, if a FieldWorks user had edited it before and another one sends anything at a bad moment. The same happens with FieldWorks users alone. Steps in #256.

**Tried in the app,** this commit's code without the last viewer fix, in Chromium: see the review record.

**Tests and CI:** `QueryPerformanceTesting` failed whenever it came late: linq2db's cache of compiled queries, 10,000 for the whole process, was full of those of other test projects. The test clears it first now, with the same limit, and takes 0.12 and 0.23 of 0.5 microseconds per word in a full run. An app has one set of queries and can't fill it. The sync simulator has two CI jobs of its own, because the new scenarios took the sync checks past 45 minutes.

**Seen in the kind run, not from this batch:** if somebody asks for a sync again while a project's very first sync has created its database, but not written the project data yet, FwHeadless answers that request with "Sequence contains no elements" (`CurrentProjectService.GetProjectData`). The first sync goes on. `SoftDeleteProject_DuringSyncInProgress_ReturnsGqlError` ran into it once.

**Known failures that left the lists of the sync checks before, and why:**

| Test | Fixed by |
| --- | --- |
| `Sena3`, `Untidy`, `FilledIn`, `Sense_MovedToAnEntryWithoutSenses` | #171: a moved sense takes its grammatical info along |
| `PartOfSpeechThatSensesShare_Changed`, `PartOfSpeech_ChangedToThatOfAnotherSense` | #111 |
| `Components_Added` | #154: new links are added from the side of the complex form, so in its order |
| `MorphType_EditedInFwLite`, replay `cdaa868cb260` (homograph numbers) | #193: morph types reach FieldWorks |
| `PrivateWritingSystem_AddedInFwLite`, the other retries after adding a writing system, and three findings of replay `cf1566a28cb7` | #200. The font still differs, on purpose |
| `Entries.Senses.SemanticDomains.Description` in the upgrades from old-1 to old-4 | #217: a sense read from FieldWorks has no description any more, so old senses without one aren't outdated. The other outdated details are still listed |
| replay `547cdc6ee4d9` (crash) | #200 at 510ef1b5c, see below |
| replay `cf1566a28cb7` (fonts) | #178's newest commit: each scenario has its own shared fonts |

**New in the list:** `AnalysedSenses_Edited`. After a change of the part of speech, #111 also removes the feature structure that is left empty. FieldWorks leaves the empty one. Nothing is lost, but #111 and #178 should agree on which it is to be.

**Replay `547cdc6ee4d9`: #200 refused a healthy project.** FieldWorks had a writing system with an old code, like `en-Latn`, and replaced it. #200's check took the code for one that is spelled differently, because FieldWorks would shorten it today, and every sync of such a project stopped. Before #200 it crashed there, so those projects couldn't sync either way. Now they sync: the old one isn't added back to FieldWorks, FW Lite keeps it. **Limit:** if someone types text in the old one in FW Lite afterwards, the sync fails without writing that text anywhere else.

The replay now runs to its end and finds things that the crash hid. They are listed as known failures, none of them new faults:
- The old writing system stays in FW Lite, as every removed one does (upstream issue 3204).
- Two private languages had lost their names in FieldWorks' files. Sync fills them in, as #200 intends.
- liblcm reads the same abbreviation for the old code and the shortened one after the project is opened again. That both share one entry in the settings is a conclusion from the saved files, not read in liblcm.
- FieldWorks ignores another name for a registered language, so the second sync takes it back.

**For the next session**

- **A test failure that can come back, not caused by the combination:**
  - In run 51744268304, on the first attempt, 40 tests in `FwLiteProjectSync.Tests` failed (the second attempt is green) with "The given key 'fr' was not present in the dictionary". libpalaso's store of shared writing systems breaks for good if another process saves a new writing system between this process adding it and saving it. The test projects run side by side and start with an empty store. Proven with a throwaway test (not committed) that fails every time. #164 only covers projects within one process. It can also happen when FieldWorks and FW Lite run together; every project with that writing system then fails until the app is restarted.
- #226: tell the word list when restoring a word renumbers another one.
- #111 (lane 3) and #178 (lane 2): decide about the empty feature structure, then drop `AnalysedSenses_Edited` from `FlexJudgeKnownFailures.cs`.
- #117 and #200: `SyncChangeCountTests` must set up `GetWritingSystems` and not count it as a write.
- #180's "one way to publish" becomes safe with Harmony PR 7, which is in here.
- When this branch gets a newer branch, merge in batches and push once: every push cancels the running CI and kind run.

Checked together, no fault found:

- #144 with #125: search finds a restored entry by all its fields again, also on a second device.
- Harmony PR 4 with #125: an example that a late move saves from a deletion is found in its new entry. The new test fails without Harmony PR 4. 160 random rounds of edits, moves, deletes, restores and syncs left the index equal to a rebuilt one.
- #135 with #127: a match in a field that the view hides is still shown in the extra line. This closes the known limit in #135.
- #133 with #162: stepping to the next word saves the text that is still being typed. There is a new test.
- #133 with #148: the tests for unsaved edits and for input methods pass together.

- A project made by `develop` (the sena-3 one from the tests) opens, gets the variants from FieldWorks and syncs. The result is the same as on #168, except for the random ids of the links.

Found here, to fix on #168: when the first variant link that is read has no headword in the default writing system, linq2db logs an error ("Mapper has switched to slow mode") on each such read. The values are right.

Found here and fixed on its own branch: a background sync could bring back a deleted project as an empty file (#133, 3643ae4af).

### Review record

| Review | Done | At commit | Result |
| --- | --- | --- | --- |
| Risk agent | no | | |
| /polish | no | | |
| /code-review | no | | |
| Devin | no | d48dc40f7 | started, but it skips this pull request |
| CodeRabbit | no | | |
| Using the app | yes | 4b592f15a | Web version (development build) in Chromium, a desktop and a phone size window on one FieldWorks sample project, about 25 minutes, with sync rounds against its FieldWorks file. Added and edited words, linked a variant while the other window was typing, set custom texts, merged through the API, edited the moved meaning, restored the merged word, deleted a word with three components while the phone was typing in it and restored it, added and moved a meaning, commented on a word that was merged and brought back, filters, activity. FieldWorks had the same each time, and each second sync was empty. No text was lost. One fault, fixed on #224: opening the merge in Activity broke the whole view. Left: with a custom text, the activity line of a merge says only "Changed Singular", not that words were merged; on a phone the "Variant" badge cuts a four-letter headword to "zu…"; the "Meaning" button covers part of what is below it, and at 1280 pixels the comments panel cuts off its "Conversation" button. **Not tried:** moving a meaning to another word on screen, login, a server, recording, WebKit, FieldWorks itself. Earlier rounds at c957a93a2, 55a717d6b, 0bc879b93 and b0b9a0de9 covered more screens |
| Second reader and user for batch fourteen | yes | e945393b3 | By an agent that had not written it. **First as a user**, web version (development build), desktop and 360 to 390 px: two devices with a stand-in for the server, and the real sync service with a FieldWorks file, compared raw after each round. Merged with chosen values, combined meanings, custom texts, recordings, pictures, a variant, a complex form and a comment; undone before and after the sync; both devices merged opposite ways; one had the merged word open with unsaved text; FieldWorks merged, deleted and edited the words meanwhile; delete, undo and restore in turn; a FieldWorks project opened directly. Four faults, all fixed, tests first (listed above). Every second and third sync was empty. **Then the code**: `CustomTextMerge`, `merge-plan.ts`, `customTextsChosen` and `EntryView.svelte`. Seven planted bugs: four noticed, three survived and have a test now |
| Using the app after batch fifteen | yes | baeaa105a | Web version (development build), Chromium at 1280 px, a new example project, analytics off: two new words, a third one with a duplicate added as a meaning, undone, two words merged, Activity. All as expected, and the draft was gone. Not tried: a phone size, a sync, FieldWorks projects |
| Second reader for `CustomTextMerge` | yes | f76212265 | by an agent that hadn't written it, own list first. One loss (a device that doesn't know the field, above) and one in #256's texts (747f9bd96), both fixed, tests first. Six planted bugs: four caught, two survived and have a test now (an undo brought back a text that somebody had cleared; a text left out on purpose came back) |
| Reading the commits that only their author had read | yes | d689014b1 | by the agent that merged the tenth batch, reading only: #167's 43506a617 (picture captions), #133's 95e24fc84 and fb9078dfc, #233's f01218b0c (batches of reversal entries), #227's 4b614297b, #228's f29dcfd44, #243's e1467d052, #220's cb766612e, and the product code of #223. No fault found |
| Second reader for the `[combined]` commits since 76c1f5b2a | yes | 0dc5e0791 | By an agent that had not written them, own list first: 9ec4c4b3f, 17dbe92ef, 400827b99, 31f3eb84f, 0dc5e0791 and how the clashes were solved. One fault, the one of #144 and #268, fixed here too: a word that was left while Restore or "Undo merge" waited could be typed in after coming back, and the older text replaced that. Planted bugs: four of seven were caught; the other three are covered twice in the code, and with all the guards taken out the tests fail |
| Independent reader for the second half of batch eighteen | yes | 9d70d9e0b | By an agent that had not written it, own risk list first. **Two faults fixed, tests first:** the undo of a merge and a swapped lexeme form (it was listed as a rare limit, but it also happened after a sync), and a random order of homographs with the same number. **Proven and brought to #285, #293 and #298:** Activity couldn't open a link with one word at both ends. **Custom texts:** a table of 1,152 cases (who merges, who edits what, before or after, undone or not, words older or newer than the last sync, single and multi-language text, words and meanings) with two devices and a FieldWorks file: each third sync was empty, all sides were equal, and only texts that two devices wrote without knowing of each other were replaced. Random histories with new seeds: 75 of custom texts, 75 of merges, 180 with restores, 47 with FwHeadless' own worker stopped at any point. **Seven planted bugs:** four caught, three survived and have a test now. **As a user,** web version (development build), Chromium, analytics off: a FieldWorks project (sena-3) opened directly at 1,300 px and at 375 px (search, typing, merging, the merged word in another window, deleting, restoring, the list of duplicates), and an example project with merging, three ways to undo, Activity and history. No fault found. Not tried: a real phone, WebKit, login, a server, FieldWorks itself |
| Reader of batch thirty-one | yes | 901072ea1 | by an agent that hadn't written any of it, own list first: c62bd8bdb as merged here, the fixes of December 31 on #157, #167, #251, #303, #336 and #375, and the lines that each merge since 95b9c1057 left out (nothing lost). Two faults, fixed on claude/lab-reader31 with tests that fail without the fix. **3e5ffe20c:** a link to a word or meaning that was merged, added while its other word was deleted, was lost when that word was restored; the search for words to look into took merged for deleted. **24cbd0b60:** what was typed in a deleted word stayed in the browser when another window deleted the project, and the forgetting there had no test. A check of the sync was too narrow (52f6fc8e3): where neither side saw the other's move of a meaning, both moves have to be there now. Not run: WebKit, the live sync, the kind run, the real app |
| In the combined branch | yes | 1d5ede29a | This is the combined branch. CI is green: FW Lite 51992095119 (all .NET tests, sync checks with replays, the simulator with a server killed at every step, UI tests in Chromium and WebKit), API 51992095079, UI 51992095083 and the kind run 51992089047 on the first attempt, Harmony 51992095063 on the second (a timing test, code unchanged). Before that, at d48dc40f7, green too |

**Changed since the last review:** 4f4160096: batch thirty-nine: a citation form that somebody types in a word is kept when the other side merges it meanwhile (#288), and tests for what is kept of deleted words (#385). **No migration, no model version, no change type.** **Final state:** 4f4160096 on `claude/lab-batch39`, which `claude/everything` is at. **Who read what:** the last cure of batch thirty-eight (9b1c1a336) was read by a second agent: no fault, five bugs planted, two caught, and the other three have tests now. Run by the author: 1,267 FieldWorks tests and 414 of LcmCrdt about merging. **Read by nobody but their author when this was built:** the cure of the citation forms (eb6d0882a). **CI:** at 4f4160096, the state here, Fork FwLite 53139840684 and the kind run 53139843277 are green. The separate API, UI and Harmony workflows were not run again: none of their own code changed.

Before that: 9b1c1a336: batch thirty-eight: what FW Lite changed in the parts that FieldWorks took out of a deleted word is kept (#385), a project whose update failed doesn't sync (#257), and tests for new kinds of data, restores with an older app and the large project (`claude/lab-guards37`). **No migration, no model version, no change type.** **Final state:** 9b1c1a336 on `claude/lab-batch38`, which `claude/everything` is at. **Who read what:** the first cure of #385 was read by a second agent, with a table of every edit in FW Lite, every edit in FieldWorks and everything that FieldWorks can take out, each in a word that is deleted and in one that isn't. It found four faults, all fixed. Of 12 bugs planted there 11 were noticed, and the last one has a test now. **Read by nobody but their author when this was built:** the last fix (9b1c1a336), the cure on #257, and the list of what Chorus loses. A next reader has started with the first of them. **CI:** at 9b1c1a336, the state here, Fork FwLite 53124494982 (.NET, Chromium, WebKit, the sync checks and the simulator) and the kind run 53124497522 are green. The separate API, UI and Harmony workflows were not run again: their last green runs are those of batch thirty-seven, and none of their own code changed.

Before that: 192651811: **Added in the thirty-seventh batch** (all from lane 2: what a merge stores, a dictionary with 40,000 words, the texts of the app, an hour of work on two devices, and faults found on the way). **One migration, no model version and no change type:** `20270101050000_AddRowsOfEntrySearchTable` adds a small table to each device's database, filled from the search table, and nothing of it is synced. The next batch still takes model version 11. **What is stored changed:** `Merge:Entry` and `Merge:Sense` have a new member `SeenCommits`, and `Included` names everything that was merged into the two words or meanings, directly or through others. This form is meant to be final for release 2. **Harmony, in the folder here:** the write-ahead log is cleared after an upgrade that rebuilds the snapshots (39b4b458f, #188).

**Test projects made with earlier builds:** make new ones, as said at the top. Here is why this time. Merging was never in a release, so no real project has the older form. Nothing crashes on it, but the rules by which merges, their undo, and deletes of merged words apply changed too, without a model version, so **nothing recalculates by itself:** a device that has such merges keeps its old result, and one that downloads the project now can get another. In the new rules a merge that didn't name what had been merged before doesn't apply (both words are there), or a delete brings a merged word back, and a text that somebody left out can come back beside the other, because nothing says that they had seen it. Projects without merges aren't touched by this.

| Pair | Change |
| --- | --- |
| #288, #298 and #407 | A merge records the commits that its author had seen in the words and meanings it joins. So a text that they left out stays out, and one that arrived too late is kept. Before, that was guessed from the order of arrival |
| #288 | **Fault found here:** a text that arrived between looking at the two words and merging them counted as seen, and was hidden for good |
| #407 | **Fault found here:** after merging A into B and B into C, a text that was left out came back. What is taken along says now which word it is from |
| #288 and #407 | A commit that the author's app couldn't read completely isn't named as seen. Writing a late edit is tried again when it failed, and what a device wrote before its app knew merges is taken along |
| #288, #144, #143 and #407 | Following merges stops at a repeat, in restores, late edits, moves and reversal entries too |
| #288 and links | A link between two words that were merged meanwhile comes back with "Undo merge" |
| #192 and the migration | A save finds the search record of a word by its row. An index inside the search table would have kept a project from opening where SQLite is strict, so it is a table of its own |
| #430, #191 and the history of a word | With 40,000 words: the history of a word 12 ms instead of 262, comparing all words in a sync 0.9 s instead of 6.4, and a save 12 ms instead of 32. The letters beside the list aren't found again after every edit |
| #431 | Three faults that stopped every later sync: a writing system hidden in FieldWorks, a link that was turned around, and a link to a moved meaning |
| #258 and #324 | A Send/Receive that worked isn't taken for failed because of an error on the way. The advice for an unreadable record can be followed |
| #428 | **Fault found here, `develop` has it too:** the log file had every statement with the texts of the dictionary. Not any more, and the calls of the page are logged only in development |
| #429 | History and activity show the new translation, not the example sentence |
| #427 | In WebKit, what a closing window wrote last was lost. It is kept |
| #432 | Messages with Undo or Restore no longer lie over the add buttons of a word, or over New on a phone |
| #379 | A word with only a recording or photo has its name on its page too |
| #331 and #218 | A project that can't be read isn't called "Only on this device" |
| Texts of the app, lexbox.org, emails and the guide | About 130 corrections, comments for translators, and translations back that a rewording had dropped. A sync that can't read a change says so. A sync over Wi-Fi with a full device says so |

**Known limits:** When two people merge the same two words at the same time and one left out their own text, it comes back, visible, with a message. An own edit of the remaining word, with a merge dated on its arrival and the app closed right then, isn't put back. A crash still loses the field with the cursor, where no draft is kept. Reloading the page ends a Wi-Fi session without a word. Opening a FieldWorks project shows grey rows for up to 26 seconds on a busy machine. Those of batch thirty-six still hold. **CI:** all five workflows are green. At e8b21b16f: Fork FwLite 53106184269 (.NET, Chromium, WebKit, the sync checks and the simulator), the kind run 53106184384, API 53106184517 and UI 53106184664. At 192651811, the state here: Harmony 53110185434. Between the two only Harmony's tests changed: its performance tests run after the others.

Before that: 51797611e: **Added in the thirty-sixth batch** (drafts that survive a killed app, the page for adding words when somebody else signs in, faults found with a big project, and lane 2's list of open faults). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony, in the folder here:** a push that fails is sent again in parts (#188, f592124ca), and an edit whose creation is missing is left out (cd5b1e787 on `claude/dynamic-changes`).

| Pair | Change |
| --- | --- |
| #427 and #167 | Text typed in a dialog or a comment is there again after the app was closed or killed, for its own user and for 30 days. The help page says so. A meaning or example that is brought back says so |
| #427 and 46aa4e08c | Two solutions. The copy in IndexedDB stays, the one in the local storage is taken out whole |
| #427 and #225, #349 | Before a project is deleted from the device, its question counts these drafts too, and they go with it |
| #316, #373 and everything above | A typed word is on the device from its first Enter, what was said stays while its word is saved, and Enter adds a removed word again. **Fault found here:** a word removed before the dictionary answered came back at the next start |
| #355, #374 and #167 | When somebody else signs in, the page for adding words starts again for them. Nothing more is sent for the words of the one before, they wait on the device |
| #343 | On a phone, the letters took a dialog that slides in for a keyboard and moved to the top for good |
| #412 | The task for semantic domains starts on its field |
| #199 | Comments stay unread when the app is stopped while a sync finishes. What arrived is announced also when the sending failed |
| #331 and every new project | A project isn't listed until its first download or import is complete, and a second running app can't replace it. **Two solutions met,** one is left |
| #425 | A big project comes from a folder in about half the time. With 25,000 words it took 145 seconds before, most of them after everything was stored |
| #426, #202 and #284 | Custom views, plugins, custom fields and variant types have the same order on every device |
| Lane 2: words that were merged or deleted | Meanings that FieldWorks took out of a word stay when FW Lite deletes it, a word merged into a deleted one stays, and a meaning moved into a word that hasn't arrived stays in its old place |
| Lane 2: Send/Receive | A failed hg isn't taken for no changes, a merge lost with a damaged file isn't taken for sent, and a project that an older server reset is noticed |
| Lane 2: sync | An edit whose creation is missing no longer stops a download, a failed push goes in parts, more than 32,600 deleted things are no limit, and a lost picture is downloaded again |
| Lane 2: screens | The Edit word dialog keeps text typed while its word was merged. The Sync dialog says Unknown, not -1. The note about Restore names allomorphs |
| Lane 2: try-out routes | Two routes for merging without a check are gone from the web version |

**Known limits:** a dialog that is open in front during a crash loses its text, except a comment. A half-typed word without an Enter can lose its last minute when the app is killed. A request that was sent already counts for whoever is signed in when it is handled. After opposite merges on both sides, a custom text can be there twice. Those of batch thirty-five still hold. **CI on 51797611e:** this state never went to `claude/everything` on its own. Its last run, Fork FwLite 53107068455, was cancelled, because batch thirty-seven holds all of it and ran instead, green. Before that, the kind run 53090776377 was green at 125981686 and API 53079681063 at eb2506635; after them only tests changed, and no server code.

Before that: 3ef316763: **Added in the thirty-fifth batch** (small screens and keyboards, photos that wait for their word, late work on merged words after a first upload, two memory leaks of the page, and a newer Svelte). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #349 and #375 | A photo without a word, taken for a line of the list, waits on the device for its word, also after a restart. What is said or typed at that line later becomes one word with it |
| #349, #375 and two people on one device | **Fault found here:** somebody else who signed in while the page was open said a word, and it was put on the photo of the person before |
| #349, #375 and the bin | **Fault found here:** a photo that was thrown away without a connection came back with its line, and then stayed when the connection was back |
| #355 and #374 | **Fault found here:** a typed word that still waits for the dictionary's answer could be taken over by two windows. Thrown away in one, it was added by the other |
| #343 | A letter reached with the arrow keys stays chosen on a slow page. **Fault found here in that fix:** after a click into the text, Enter still typed the letter |
| #407 and sync nearby | After a first upload the app also takes along what a sync nearby couldn't, and what a merge left out stays out |
| #421 and everything | Svelte 5.63.0 lets go of what an `{#await}` block has shown, and in a release the console no longer keeps every answer of the backend. A filter hides four of Svelte's new warnings, about old syntax, and no others |
| #190 and #399 | A task doesn't count a word whose text was given up, and its review leaves it out. The review says which meaning or example each row is about |
| #190, #144 and examples | An example with only blanks counts as none, in both kinds of projects, in the demo and in the tasks |
| #399 and #407 | A text that can't be saved is named within a second, also when nobody answers whether its word was merged |
| #268 and #380 | After "Undo merge" in the history of a word, the history shows it at once |
| #412 and #298 | Down goes from the search box to the results in the word picker, and in the picker for merging, which has a test now |
| #350 and #382 | The phone keyboard leaves no field cut off any more: up to 9 pixels stayed below the edge |
| #422 | Texts are compared by words where only a letter or two stayed by chance |
| #354 and #144 | A deleted word doesn't offer to begin a conversation |

**Known limits:** Two texts typed one after the other for the same word in a task, the first refused and the second saved: the count can be one too low. With a second photo for the same line, the first one isn't on the card at once after the second was thrown away. Those of batch thirty-four still hold. **CI on 3ef316763,** the state here: Fork FwLite 53052342315 (.NET, Chromium, WebKit, the sync checks and the simulator) is green. API, UI and the kind run 53048048534 were green one commit earlier, at a3b943544; only two browser test files changed since.

Before that: 63ee5914a: **Added in the thirty-fourth batch** (what the replays of a public sample project's whole history found, fonts and sorting rules, the user guide matched to the app, empty examples, and merges that left a meaning twice). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #420 and FwHeadless | **Fault found here:** once FwHeadless had saved a writing system, a font chosen in FieldWorks afterwards never reached FW Lite. liblcm keeps fonts as the settings of the user that saves, and those win over the project's file. The server deletes its own settings file before it opens a project |
| #200 and FieldWorks | **Fault found here:** somebody changes the sorting rules and deletes the writing system before the next sync. It came back with the older rules of FW Lite. Now it gets those of the deleted file, unless the machine knows a newer version |
| #132 and #200, #420 | Many findings of the replays are no longer "known": homograph numbers, fonts, sorting rules and references that link nothing now have to come out right. **One check had become looser and is closed again:** what is in a reference that links nothing has to stay too. After a corrected homograph number both sides are now compared directly; until then only the second sync showed a difference |
| #288 and the replays | The replays ran again on the merges that no longer leave a component or a reversal link twice |
| #419 and #185 | #419 was taken over alone first and is merged now, in one version. A text that was cleared elsewhere is named after its word was left too |
| #419 and the messages of #412 | Closing that message gives the focus back to where it was |
| #144 and #397, #190, plugins | An example without a sentence or a recording no longer counts as an example: in the filter, on the dashboard, in the tasks and in the example plugins |
| #399 and #298 | A text typed in a task, for a word that was merged meanwhile: the message names the other word and no longer says "deleted". It is the only one: #407 speaks only of texts that were saved |
| #355 | **Fault found here:** when the page for adding words was slow to appear, the box for the word took the focus from the meaning, and the typed meaning went into the word. Rare; seen in WebKit under load |
| #355 and #162, #346 and #332 | Only tests: "Word A-Z" and "Search" are new labels, and two tests looked for the old ones |
| #352, #298 and #144 | Only a test: it pressed "Delete" within a frame of the dialog opening, before the dialog took the focus |
| #132 and #420 | A complex form reference that sync only emptied is a finding, not a kind of edit that the replays have to cover. A new check: another font from FW Lite is the only default in the file of that writing system, and nothing else changes |

**Known limits:** Rules that were changed and deleted on another computer than the one that syncs can't be found, so the ones that FW Lite had come back. Those of batch thirty-three still hold. **CI:** on e0e22f30a the API, UI and kind run were green. On 63ee5914a, the state here, which changes only the viewer since: UI, .NET, Chromium, the sync checks and the simulator are green, and one WebKit test is red, `field-above-add-button.test.ts:10`. It is real but only cosmetic: when the phone keyboard opens, up to 9 pixels of the field stay cut off. Its cure (aa26c7fd7) comes with the next batch. Two earlier runs were red, and tracing each test found two faults that people would have met: a text typed in a word that disappears meanwhile was named nowhere if the question what it was merged into got no answer, and on a slow page a meaning went into the word's field (#355). Both are cured here.

Before that: 0c1b4beaa: batch thirty-three: `claude/lab-design32-fixes` with its reader, lane 2's part (#407, #412 and newer commits of #144, #302, #327, #380, #406 and #413), lane 3's part (#415, #416, #417 and #251), and the parts listed above. No migration, no model version, no change type. **Final state:** 0c1b4beaa on `claude/lab-batch33`. **Who read what:** one agent read `claude/lab-design32-fixes`: 5 faults, each fixed on its pull request (#167, #399, #417) with a test that failed before, and 11 planted bugs, 6 of them caught, 3 now have a test, 2 change nothing because a second check does the same. The parts of the lanes have their reviews in their own records. **Read by nobody but their author:** those five fixes and the merges made here. **Merged by hand:** a plugin's batch (the check after the approval, and the batch's own earlier changes), the list of projects on the home screen, and three tests of recordings that relied on the demo storing more than the difference. **Really ran here, all passed:** 456 tests of the app's services, 309 CRDT tests (merges, late edits, opening), 71 sync tests, 104 of FieldWorks projects, 72 of the server's media files, 2 with two FieldWorks users who work on a word that is merged, 2,429 unit tests of the viewer, svelte-check, eslint, no pending change of the database model. Playwright in Chromium: about 900 tests; two of plugins time out in this container, as before, and what failed at high load passed when repeated, except one test of audio that needs more than its 30 seconds here. **CI on 0c1b4beaa,** the state here: UI 52976072033, API 52976068980, FwLite 52976066162 (.NET, Chromium, WebKit, the sync checks and the simulator) and the kind run 52976074640 are all green.

Before that: 7c8ef3323: batch thirty-two: the reader of batch thirty-one, lane 3's and lane 2's parts with lane 2's reader, `claude/lab-open-word-31` with its reader, newer commits of the pull requests in the table, and the parts listed above. No migration, no model version, no change type. **Final state:** fc22d76ea on `claude/lab-batch32`. **Who read what:** one agent read batch thirty-one, one lane 2's part, and one the saves of the open word. Lane 3's part has its reviews in the records of #408 to #410. **Read by nobody but their author:** the last fixes of those readers, and the merges and the four new tests made here. **Merged by hand:** the comparison before a save in a FieldWorks project (two branches had it before the edit, it is inside now), the web API's answer for a word that is deleted meanwhile, and the judge of both sides on one word. **Really ran on fc22d76ea, all passed:** 70 tests of FieldWorks projects (edits side by side, custom fields, refused saves), 8,900 of the shared model, 16 of saves through the app's service, 110 CRDT tests (restoring, updating words), 170 sync tests (restoring with random histories, the web API), 627 unit tests of the editor and restoring, 60 UI tests in Chromium, svelte-check and eslint without errors, and no pending change of the database model. FwHeadless, the server's tests, the simulator and FwLiteWeb build. **Ran before the last merges, all passed:** 874 CRDT tests, all 455 of the app's services, 498 sync tests, about 300 UI tests in Chromium, and the order of meanings in 13 pairs of edits with all twelve timings, without a finding. In 86 random histories with restores and merges the search for restored words left out nothing that a full look brings back. All 2,389 unit tests of the viewer ran once; two about reading events failed on the busy machine and passed alone. With the comparison moved out of the edit again, the new test with four windows fails. **Not run here:** WebKit, the live sync, FwHeadless with Mercurial, the replays, E2E, the real app with a real backend after the merges, the Android app, a real phone, FieldWorks itself. **CI on fc22d76ea,** before the last three branches: API, UI, .NET, Chromium, the sync checks, the simulator and the kind run are green. One WebKit test was red twice, and it was a real fault in every browser: a late refresh took the note with the replaced text away. Cured on #185 (ac2bf9b91), read by nobody else yet. A fresh reader used the real app and fixed five more faults: a restored example named after its meaning in Activity, a meaning's own history that named the word, subsenses that lost their tree when a deleted word was restored in a FieldWorks project, the meaning index read in the middle of an edit, and a false line in "What changed". After these merges svelte-check, eslint and 55 tests of the FieldWorks backend passed here; the rest is left to this commit's CI.

Before that: 901072ea1: batch thirty-one: `claude/lab-harden399`, both readers of batch thirty, `claude/lab-shipped-setting` with #143, newer commits of the pull requests in the table, and the parts listed above. No migration, no model version, no change type. **Final state:** 901072ea1 on `claude/lab-batch31`. **Who read what:** a second agent read `claude/lab-harden399` (list of risks first, then the code; six planted bugs, all found by the tests; five faults, fixed). Two agents read batch thirty. A judge read `claude/lab-shipped-setting` and #143. **Read by nobody but their author:** the judge's last fixes on #143 (ad2cf7b9c) and in the sync tests, the fixes of the two readers, the fixes made in this batch (#157, #167, #251, #303, #336, #375, #349, #355, and deleting a project that another window has open), and the merges. **CI:** see the end of this paragraph. The run of the setting alone, 52896895725, was cancelled, because these cover it. **Really ran on f1b4dfba8, .NET, all passed:** 34 random merges and merges for older apps, 273 sync tests (restoring, late moves, saves after merges, both backends' results side by side), 225 CRDT tests (restoring, updating words, the search index). The simulator, the sync checks, FwHeadless and the server's tests build. **Ran one merge earlier, before the setting came in, which changes nothing in the viewer:** 93 tests of the comparison and the wrappers, 14 for FieldWorks projects, 1 of a refused save through the app's service, svelte-check without errors, eslint without errors, 2,309 unit tests of the viewer, and 245 of 245 UI tests in Chromium of the pages touched. **Real app with the real backend, at 1280 and 390 pixels, before the readers' branches came in:** a half-typed word of one user isn't shown to the next, the question before deleting names it, nothing is left in either window after a deletion while another window has the project open, and two windows in the same gloss show the note. The custom field, the caption and the part of speech were only tried in the demo project. **Not run here:** WebKit, the simulator and the live sync, FwHeadless with Mercurial, the replays, E2E, the kind run (part of it in CI), the Android app, a real phone, FieldWorks itself. **After that text was written:** 999a6750c names the new condition in two mocks, and `claude/lab-reader143b` came in as c95fb34dc; 901072ea1, the state here, only changes a CI file. A fresh agent had read the server's repair of restored words (#143, c62bd8bdb): in 1,159 small histories without a repair by an app, 271 lost something before and none now. It found one fault: some restored words that need nothing were searched in every sync, 3.5 to 15 seconds for 20 to 80 of them, now 0.2. Nobody else has read that fix. 425 tests of restoring, late moves and the app's service passed on c95fb34dc. **CI on f1b4dfba8,** before those two changes: API, UI, WebKit, Chromium, the sync checks, the simulator and the kind run are green; red were only the two tests with those mocks, and the job with the fault scenarios was cut off at 45 minutes without a failed test. It is split in two now.

Before that: 8f2940bd3: batch thirty: #397, #398 and #401, newer commits of #125, #126, #127, #132, #162, #192, #293, #298, #321, #390, #392 and #396, the lab branches in the table, and the parts listed above. New in FW Lite: one migration of the search table (`20261230212754_AddNotesToEntrySearchTable`), and the saved description of the database has its column. No model version and no change type; on the server nothing new. Harmony is as before. **Final state:** 8f2940bd3 on `claude/lab-batch30`. **Not in:** `claude/lab-harden399` and `claude/lab-shipped-setting` (not final yet; the second one has a fix for #143, db9f50fca, that isn't here), and so the newest commits of #399 (d41502648), #143, #167, #185 and #390. **Who read what:** a second agent read batch twenty-nine, judged the replays and read the order of glosses. Nobody but its author read #397, #398, #401, the last change of that order (a76a66179) and the merges of this batch. CI on this state wasn't read yet: Fork FwLite 52885686811, Fork API 52885689456, Fork everything 52885691818. **Really ran, .NET, all passed:** 532 CRDT tests of search, filters, the list by gloss, migrations and the saved model; 147 of the index after edits and merges, model versions, restoring and merges; 422 for FieldWorks projects of search, filters and sorting; 316 of the sync (homographs, merges, late moves, saves after merges, and sena-3 with the saved project, which doesn't have to be made anew); 101 sync checks (upgrades from old releases and the comparison of project files). The last commits only change tests; the 7 tests of the index they touch ran again. No pending model changes. **Upgrades with the real app:** sena-3 (1,462 words, one with a note) saved by the builds of 61408af01 and of `develop` (a4187395b), opened by this one and killed at 12 moments each. 22 of the 24 kills came before the project was open. Every time the next opening finished: the last migration, all words in the index, the note in it, no lock left, and the same content of all other tables as after an undisturbed upgrade. **Viewer:** svelte-check without errors, eslint of the changed files, texts extracted, 2,238 unit tests. **UI tests in Chromium, with a limit of 60 instead of 30 seconds:** 201 of 201, 210 of 211, 213 of 213 (2 skipped, because saving a recording can’t be cancelled there). The one failure was a race in a test of #162: the list scrolls to the opened word by itself, and the test then clicked another row (seen in a trace; 2 failures in 56 runs before the change, none in 40 after). **Found and fixed here:** the check of the search index after random edits compared neither notes nor custom fields. With a planted mistake that skips changes of a note it passed; now it fails with it. **Not run here:** WebKit, component tests that need a browser, the live sync and simulator of the sync checks, the replays, FwHeadless, E2E and the kind run (started in CI), the Android app, the app by hand, a real phone, FieldWorks itself. **CI:** the API run and all .NET jobs of Fork FwLite were green on 8f2940bd3. The rest was cancelled in favour of batch thirty-one, which holds this one. **Two readers** then read this batch: words that look the same and match by a gloss came in another order than in FieldWorks projects (#125), and text typed in a word that had been merged away was dropped without a word when the page was closed (#298). Both are fixed in batch thirty-one.

Before that: efc5a42f0: batch twenty-nine: #391, #393, #394, #395, #396, #399 and #400, #365 with #373 to #375 recorded, newer commits of #167, #185, #251, #293, #316, #349, #355, #385, #390 and #392, the lab branches in the table, and the parts listed above. New in FW Lite and on the server: no migration, no model version, no change type; the saved descriptions of the database, the change types and the model versions are the same as in batch twenty-eight. Harmony is as before. **Final state:** cf71a9d75 on `claude/lab-batch29`. **Not in:** #397 and #398 (`claude/lab-field-filter`, still being read), `claude/lab-replays-2` (its findings are being judged; only #293 c032e20d3 came in, which a second agent is still reading), `claude/lab-batch29-lane2`, `claude/search-index-only-when-changed`, and newer commits of lane 3, #392 and #293 (3766d9e46, tests). **Who read what:** #391, #394 to #396 and #399 were read by a second agent and #385 by a third. Nobody else has read the merges of this batch or the fix for a meaning that moved (0183588aa on #399). Whether #393 and #400 were read wasn't checked. CI on this state wasn't read yet: Fork FwLite 52866123501, Fork API 52866126113, Fork everything 52866128553. **Really ran, .NET, all passed:** on the final code 86 CRDT, 107 FieldWorks, 63 MiniLcm and 1 FwLiteShared test of saves and their conditions, and the 8 new tests of saves after merges. On states before the last merges: 286 of the sync (merges, merges for older apps, random merges, variants, sena-3 with the saved project), 159 of late moves, typed texts in merges, homographs and saves after merges, and 357 and 121 of the CRDT (merges, moves, model versions, the saved model). FwHeadless: 182 passed, then the run hit its limit of 25 minutes, so the rest is open. **Viewer:** svelte-check, eslint of the changed files and texts extracted, on the last sources. Unit tests: 2,213 passed, and one file ran out of time in its setup on the busy machine and passed alone; 629 of the touched folders again at the end. **UI tests in Chromium, with a limit of 60 instead of 30 seconds:** three runs, 189 of 190, 292 of 293 and 208 of 209 passed. The first failure was a race in a test of #392: it sent the answer before the app had asked, so it waited forever (proved with times). The second was an empty page on the busy machine, passed in the third run. The third was a step of a #390 test that does nothing here; changed, 3 of 3 passed since. **Found and fixed here:** a save of #399 that must not replace anything replaced a newer text when the meaning was in another word by now. The test failed first, here and on #399. **Not run here:** the sync checks in `SyncChecks` (upgrades, live sync, every edit, simulator; the first try matched no test), opening a project saved by batch twenty-eight, WebKit, component tests that need a browser, the E2E tests and the kind run (started in CI), the replays, whole suites, the Android app, the app by hand, a real phone, FieldWorks itself. **After that text was written:** a fresh agent read batches twenty-eight and twenty-nine, and its branch `claude/lab-reader29` is the state here (efc5a42f0). It fixed four faults: an example that somebody had moved alone into another word was overwritten or deleted there (#399), the part of speech of a meaning that had moved was overwritten in FieldWorks projects (#399), a moved meaning took a text although its word was deleted (#399 alone), and the preview showed the old name of a renamed domain (#395 with the renamed list items, only here). About 75 random histories of #391 with #385 and undo found nothing. **CI:** Fork FwLite is green in every job on efc5a42f0, WebKit included; the API run and the kind run with all E2E tests are green on cf71a9d75, before those four fixes.

Before that: 61408af01: batch twenty-eight: #366, #373, #390 and #392, newer commits of #133, #143, #167, #180, #185, #204, #251, #260, #277, #284, #285, #295, #316, #349, #355, #361, #370, #380, #384 and #389, the lab branches in the table, and the `[combined]` parts listed above. New in FW Lite and on the server: no migration, no model version, no change type. Harmony is as before. **Final state:** 61408af01 on `claude/lab-batch28`. **What CI found in batch twenty-seven, fixed here:** the WebKit tests `new-entry-duplicates.test.ts:66`, `photo-and-sound-in-list.test.ts:108`, `list-state.test.ts:475` and `word-shown-as.test.ts:56` were faults of the tests. **Two tests of custom fields on the merge page that timed out while they were run here:** Vite, the development server, loads the page anew when a file of its own changes, and a .NET build in the same folder writes the TypeScript types. Shown by touching such a file while a test ran: it failed, and it passes without that. Nobody meets that in the app, which has no such server. **Who read what:** **CI on 61408af01:** Fork FwLite is green in every job on the first attempt, WebKit included, and so is the kind run with all E2E tests. The API run, on the earlier commit fd62cb825, had one red test of 1,025, `ServicesFixtureTests.CanSetupServices`: the services needed more than 10 seconds to start. Nothing on the server changed in this batch. The fixes of #284 were read by a second agent, and so were those in tasks, on the page for adding words and in the order of pictures, except for the reader's own additions. Nobody else has read #390, #392, the newest commits of #316, #349, #355 and #384, or the merges of this batch. **Really ran:** 278 tests of the sync (pictures, variants and their references, restoring, late moves, merges for older apps) of which one is skipped, 257 of the CRDT (restoring, links, order, pictures), 14 of the sync checks (every edit as FLEx does it, live sync of sena-3) and 58 of FwHeadless, all passed. Viewer: 2,200 unit tests (one timed out on the busy machine and passed alone), svelte-check, eslint, texts extracted. UI tests in Chromium: 290 and then 234 on the last screens. 9 of the second run and 2 of the first failed: one was the loss in tasks described below, one a label since corrected, the others ran out of time on a machine with several times its load. All of them passed twice with a longer limit, on the final state. **Found and fixed here:** in a task, a word is read again while the own text is being saved. An answer from before that save counted as a change by somebody else, so what was typed after the phone had locked wasn't saved, with a message at most. 6 of 8 tries on the busy machine lost it. Fixed in fd62cb825 and on #167 (dfce1c201), with a test that fails without it. **Not run here:** WebKit, the component tests that need a browser, the E2E tests and the kind run (started in CI), the replays, the random trees and merges, the simulator, the whole suites, the Android app, the app by hand, a real phone, FieldWorks itself.
 **After that text was written:** claude/lab-reader-order (1c5fd2c8e: a second reader of the rule for where an added or moved item lands, #260 898f731aa and #370 172454504) came in as 61408af01, with Chromium split in three parts in CI (8e90d170f). What FieldWorks put beside a component that FW Lite had removed went to the wrong end, and more than about 50 items beside a neighbour that is gone shared positions. The table of small histories now covers pictures, meanings, examples and components (3,571). 299 CRDT tests and 318 sync tests passed on that state.

Before that: 0937bfb64: batch twenty-seven: #372, #378, #384 to #389, newer commits of #132, #133, #167, #185, #198, #277 and #309, the lab branches in the table, and the `[combined]` parts listed above. New in FW Lite: no migration, no model version, no change type. On the server: one migration (#378). Harmony is as before. **Final state:** 0937bfb64 on `claude/lab-batch27`. #389 is the last merge (fd4631181); behind it is only a corrected test, and 916873ac4 is the state without both. **What CI found in batch twenty-six, fixed here:** the three E2E tests with two devices didn't expect the count of refused merges in the result of a sync (#357). The errors about a custom field that is there twice seem to come only from the second try on the same project (they are gone in the new kind run). A test of #379 moved a finger, which only Chromium can. `MoveSenseInTextTests.RandomMoves(seed: 3)` failed each time: since ba600305d (#308) a subsense goes back under its parent when the parent comes to the same word later, and the test took that for a move of others. It checks the parent now. **Seen in CI and not explained:** three WebKit tests, each in one of two runs (`new-entry-duplicates.test.ts:66`, `photo-and-sound-in-list.test.ts:108`, `list-state.test.ts:475`). **Who read what:** #372, #378, #384, #385 and #386 were read by a second agent each, #387 and #388 only by Devin, and not their last commits. #389 was still being read. Nobody else has read the merges of this batch. **Really ran.** With #389: 290 sync tests (merging, late moves, subsenses, merges for older apps) and 40 of FwHeadless; 7 of the sync checks (both sides on one word, live sync of sena-3) and 185 of the FieldWorks bridge (one failed, corrected as above, and passes). Before #389: 694 sync tests (moves, merges, restoring, homographs, order, media, variants, sena-3), 415 of the CRDT (upgrades, model versions, stored formats, restoring), 112 shared ones, 128 of the server with a real Postgres (sharing links, mails, members, the migration), and no pending model change on both sides. Viewer: 2,150 unit tests (three files timed out on the busy machine and passed alone), svelte-check, eslint, texts extracted. UI tests in Chromium: 134 for lane 3's first part, 200 and 265 on the last screens, all passed (files run twice are counted twice). **Not run here:** WebKit, the E2E tests and the kind run (started in CI), the replays, the random trees and merges, the simulator, the whole suites, the Android app, the app by hand, a real phone, a real mail server, FieldWorks itself. **CI on `claude/lab-batch27` at fd4631181,** one commit before the final state: the API run and the kind run with all E2E tests are green. FwLite was red in `RandomMoves(seed: 3)`, corrected in 0937bfb64, and in three WebKit tests that failed on both tries and are being traced: `photo-and-sound-in-list.test.ts:108`, `list-state.test.ts:475` and `word-shown-as.test.ts:56`. **Known faults in this state, already fixed elsewhere and coming with batch twenty-eight:** restoring a word can lose links whose meaning or word changed meanwhile, a picture put first in FieldWorks can go last, and on the page for adding words and in tasks a colleague's text could be overwritten.

Before that: 0f5bfe3a7: batch twenty-six: #349, #355 to #364, #366 to #371, #377, #379 to #383 (#379 and #380 as cherry-picks), newer commits of 39 pull requests (see the table), the lab branches in the table, and the `[combined]` parts listed above. New: no migration, no model version, no change type. `IsNumberedInReplay` isn't in it. Harmony has the two changes of #356 and #362. **Final state:** 0f5bfe3a7 on `claude/lab-batch26`. **Who read what:** lanes 2 and 3 of this batch were read independently, #143's late parts, and #293, #308 and #383 too; one agent put the rest together, and nobody else has read the `[combined]` parts of today: the direction of rich text fields (`lcm-rich-text-editor.svelte`, #366 with #377) is the one to read first. **Really ran.** On the final code: 320 sync tests (order of many items, homographs, subsenses, media, live sync of sena-3) and 746 of the CRDT (pictures, order, homographs, stored formats, what an older build keeps). Before the last merges, which only bring the pictures of #383 and tests to the backend: 1,170 sync tests (merging, moving into something deleted, restoring, custom fields, homographs, variants, import, sena-3), 1,712 of the CRDT (restoring, late parts, merges, custom fields, reviewed marks, upgrades, stored formats), 328 of the FieldWorks bridge, 8,812 shared ones, 116 of the sync in the app, all 31 normal tests of the sena-3 replays with the corrected list of known failures. Everything built, and no pending model change on both sides, GraphQL and OpenAPI unchanged. Viewer, final code: 2,119 unit tests, svelte-check (also of the Lexbox app), eslint, texts extracted. UI tests in Chromium: 267 in all changed files (one needs more than 30 seconds on this machine and passes with more time), 330 in 19 more places where features meet (one failed, see the known limits), and 64 for adding words after the last merge. Of the branches: 177 merge tests on #362 with the newest #288, before #293's last commits. **Not run:** the random trees and random merges on this state (stopped for the last merge), the simulator and its fault scenarios, the server's own tests, the whole CRDT and sync suites, WebKit, the kind run, the MAUI apps, the app by hand, a real phone, FieldWorks itself.

Before that: 5f0d5495a: (CI there: Harmony, UI and server integration tests green; one API test failed once and never again in over 100 tries, cause not found; the word list drew only four rows beside the question for new people, a real fault, fixed since; the sync checks listed known failures that were gone.) batch twenty-five: #333, #334, #337, #338, #340, #341, #343, #345, #346, #347, #348, #350, #351 (eafb65089), #352, #353, #354 (through `claude/lab-batch25-lane3` and three lab branches), newer commits of #111, #143, #144, #171, #202, #203, #222, #231, #243, #261, #274, #288, #293, #298, #302, #303, #304, #308, #309, #310, #314, #316, #321, #325 and #344, `claude/lab-small-faults`, `claude/lab-formats-2`, `claude/lab-reader-formats` (tests only), `claude/lab-tryout-22` and `-23`, and the `[combined]` parts listed above. New: model versions 9 (default view) and 10 (read-only fields), one change type (`SetViewAssignmentChange`), one migration of FW Lite (`AddViewAssignment`), none of the server. The sena-3 project only got the final name of one change (eight changes and one list), and its live sync changes nothing. WebKit runs in six shards on CI, and the E2E helper for pictures has the new label: the kind run of batch 24 failed on it. **Final state:** 5f0d5495a on `claude/lab-batch25`. **Who read what:** one agent put the batch together; nobody else has read the `[combined]` parts yet. **Really ran.** On the final code, or before commits that only touched tests or the viewer: 1,123 of the CRDT (stored formats, restoring, views, marks, upgrades), 281 of the sync with FieldWorks files (merging, subsenses of merged meanings, counting, live sync of sena-3) and 64 with random histories, 8 of random moves in the FieldWorks bridge, 1,934 unit tests of the viewer, svelte-check, no pending model change of FW Lite. Just before the last fixes: 1,731 other sync tests (3 failed, all for one lost line that counts merges, fixed, green since), 185 with moved senses, random trees and restoring, 2,057 of the bridge (4 failed, they expected the rule before #308, changed; the changed ones ran green among 369), 387 shared ones, eslint. UI tests in Chromium: 443 passed and 4 failed on old labels in the tests, then 138 of the rest; the corrected ones pass. The two of the plugin sandbox fail on that machine, on `develop` too. Not run to the end: the whole CRDT suite (stopped after 25 minutes, twice; its two failures are fixed) and its random histories, the server's tests, `SyncChecks` (built only, before the last sync fix), pending model changes of the server (nothing changed there). Not tried: the app by hand, WebKit, the kind run, a server, a real phone, FieldWorks itself. The `[combined]` code to read first: `EntrySync.ReorderSenses` (which senses the sync moves), the view at opening (`view-service.svelte.ts`) and the focus around the comments (`EntryView.svelte`).

Before that: ed81b7891: batch twenty-four: #328, #329, #323, #327, #319, #321, #331, #336, #311, #312, #315, #317, #332 (through `claude/lab-batch24-lane2`), #324, #325, #326, #322, newer commits of #164, #193, #288, #293, #298, #308 and #316, and the `[combined]` parts listed above. New: no model version and no change type, one migration of FW Lite (the search table), one of the server (sharing links, switched off). No pending model change on either side, generated types as built, the sena-3 project needed no renewal. An independent agent read the batch at eea94fc08, planted 12 mistakes (3 went unnoticed and have tests now), fixed two faults and used the app for a quarter of an hour, comparing the data. The parts added after that (from 6ea9c3694 to ed81b7891) were read only by the agent who merged them. **Locally, all green unless noted:** 672 tests of the CRDT (stored formats, model versions, restoring, merging, marks, the search index with random edits), 1,096 of the sync with FieldWorks files (merging, trees, random histories, unreadable records, sena-3), 346 of the FieldWorks bridge, 107 of the shared parts, 96 of MiniLcm, 1,794 unit tests of the viewer, svelte-check, eslint. 129 of 130 server and FwHeadless tests: `ShouldUpdateWithLatestVersionShouldReturnFalse` asks GitHub for a release, which is blocked on that machine; it passed on CI. Later 101 tests of server migrations and sharing links with a real Postgres. UI tests in Chromium, about 670 runs over three groups of files: two tests of the plugin sandbox (`submit a form`, `leave its frame`) fail on that machine, on `develop` too. The random merge tests of the CRDT alone were stopped for time and left to CI. The first CI run of the API found the clash between two server migrations, now fixed. Not tried: WebKit, a server, a real phone, FieldWorks itself. CI at ed81b7891: Harmony, UI and API green; the kind run failed in three tests that clicked a button with its old name, and one of four WebKit jobs ran out of time at test 246 of 266.

Before that: 04bbbca87: batch twenty-three: #304 and #309 (the reviewed mark, with `claude/lab-reviewed-on-everything`), #314, #310, #308, #320, the newest #166, the E2E tests with two devices (taken over as one commit from `claude/lab-two-devices-e2e` at fde561459) and the `[combined]` parts listed above. New: model versions 7 and 8, three migrations, one stored property of a meaning and two of a custom field. No pending model change, generated types as built. The sena-3 project got the parents of its 8 subsenses, and only two empty properties on each of its 3 custom fields. Put together by one agent; nobody else has read the `[combined]` parts. Locally: about 850 tests of the CRDT (stored formats, model versions, merging, restoring, marks, history, live updates), 88 of the sync with FieldWorks files, 85 sync checks (full entries, meanings, upgrades), 95 of the FieldWorks bridge, 314 of the shared parts, 1,678 unit tests of the viewer, svelte-check, eslint, 150 UI tests in Chromium. **In the real app** (web version, analytics off): sena-3 as `develop` saves it was upgraded, then synced with its FieldWorks file (1,015 changes to FW Lite, none to FieldWorks, the next sync empty); subsenses, the meaning index, a review round and a merge into a subsense at desktop width, words and the index at phone width too; then a gloss changed in FieldWorks asked for another check of the reviewed word. Nothing to fix came up. Not tried: WebKit, a server, a real phone, FieldWorks itself, an app of `develop` beside this one. An independent agent then read the batch, planted 20 mistakes and fixed two faults. All five workflows are green at this commit, the kind run included; Harmony needed a second attempt for a timing test (74 ms against a limit of 22), with no change in Harmony's code.

Before that: 025d501a7: batch twenty-two: #305, #306 and #316 (which replaces #307), the page **Add words**, which was built on this branch and says itself how to split it. It had an independent reviewer; only that reviewer has read the last two commits. No stored format, change type or migration is new. The same commit was green in FW Lite CI on its own branch (52616363861). **All five workflows are green on the first attempt:** FW Lite 52624660186, API 52624660286, UI 52624660165, Harmony 52624660260, the kind run 52624648702.

Before that: 3d0805720: batch twenty-one: the newest #191 and #301. The letter finder puts Tibetan stacks under their root letter and no longer shows a Tamil letter twice; tests for all scripts it was checked with. No conflict with anything here. The same tree was green in FW Lite CI on a lab branch (52547832630). **All five workflows are green:** FW Lite 52555458433 (one job a second time, because its runner hung while installing packages, before any test), API 52555458416, UI 52555458405, Harmony 52555458374, the kind run 52555441416.

Before that: a14034dd9: batch twenty: #303, which had an independent review, and the two `[combined]` parts listed above, which the reviewer of #303 wrote or read. No model version, change type or migration is new. Custom views now store `custom-<definition id>`. Locally: 216 tests of the CRDT (custom fields, merging, restoring), 297 of the sync with FieldWorks files, 1,579 unit tests of the viewer, svelte-check, eslint. **All five workflows are green on the first attempt:** FW Lite 52540694045, API 52540694048, UI 52540694073, Harmony 52540694044, the kind run 52540681993.

Before that: bff63c723 (**all five workflows are green on the first attempt:** FW Lite 52533889761, API 52533889711, UI 52533889714, Harmony 52533889753, the kind run 52533876229): batch nineteen: #301, #302, the merge fixes (#288, #293, #298) and #111 with what sits on it. Rare losses in chains of merges are fixed in #288; the fix in 38b36b595 has only been read by its author. Also the `[combined]` parts listed above, and docs screenshots taken again. Written by one agent, read by nobody else; #301 and #302 had their own independent review. No model version, change type, migration or Harmony code changed by #301 and #302, no pending model change, generated types as built. Locally: the tests of gloss rows in CRDT and FieldWorks projects and their comparison, restoring versions with its sync to FieldWorks, history and stored formats, 1,547 unit tests of the viewer, svelte-check, eslint, 245 UI tests in Chromium. **In the real app** (web version, analytics off): sena-3 as a CRDT project, the example project at phone width, and a small new FieldWorks project at both widths: sort by gloss, search, filter by part of speech and by what is missing, open a row and edit its gloss, undo a change, restore a version, merge two words and undo it (CRDT only). Nothing to fix came up. Not tried: WebKit, a sync from the app, a server, sena-3 as a FieldWorks project. all five workflows are running

Before that: d825d8a65: an independent reader's round over the second half of batch eighteen, see the review record. New here: the undo of a merge gives a swapped lexeme form its own text back; homographs keep their order when FieldWorks has a number twice; the newest #285, #293 and #298 (the same order fix, and links to a meaning in the linking word); and three new test classes: custom texts of 288 combinations of merges and edits on two devices and in FieldWorks, random merges, deletes and restores on two devices, random merges, undos and swaps. No model version, change type or migration is new. The swap fix and the tests have been read by nobody but their author. **CI is green at d825d8a65, on the first attempt:** FW Lite 52497980135, API 52497980139, UI 52497980132, Harmony 52497980048, the kind run 52497970351.

Before that: 9d70d9e0b: the second half of batch eighteen: the line of reactions (#281, #283, #284, #285, #288, #293, #298, Harmony PRs 17 to 19) replaces the older one for links, variants and merging, and #295's newest head, #299, #300 and the newest #133, #191 and #277. Written by one agent, read by nobody else. Merged against a base made for it (the old line, with what both sides have besides), so 73 files needed a decision instead of 128 and 126. **Found on the way and fixed here:** undoing a merge failed when the word that stayed had been merged itself since (the note of #272 looked for that word; the random merges with custom fields found it), the page of Activity would break on a link to a meaning in the linking word itself, and undoing a merge was called a restore. **The sync checks** were the first to notice a change of behaviour: 52 of 338 and 7 of 31 replays failed, all but two kinds because a known difference is gone, see above. All 31 replays and the 132 checks concerned pass now. 51 tests of the simulator passed before its run was cut off; CI runs all of it. **Locally:** 1,463 tests of the CRDT and 1,424 of the sync with FieldWorks files (each red one explained and run again), 8,759 of MiniLcm, 326 of FwLiteShared, 724 of FwHeadless and the server without a database (5 more need GitHub's API, which this machine can't reach), 1,544 unit tests of the viewer, svelte-check, eslint, 269 UI tests in Chromium of merging, activity, variants, saving and comments. Random histories with custom fields: 120 of merges (only the two listed known failures, both with a sync that no product stops that way), 36 of homographs, words without a morph type included. The sena-3 project from `develop` upgrades and syncs with 625 changes, as many as with the older line, and none to FieldWorks. **Tried in the app** (web version, development build, Chromium at 1280 px, analytics off): two windows on one project merging, typing in the merged word, undoing in three places, the list of duplicates, adding a meaning; and two devices over a sync folder that merged and deleted the same words without knowing of each other: both ended the same. Not tried: a phone size, a FieldWorks project. The test of #277 for one running app on Windows needs the MAUI workload, so it didn't run here, nor does this CI build that. **Read as a second reader:** fc0b645f8, bdbe034d1 and b619cbe74, no fault found. **CI is green at 9d70d9e0b, on the first attempt, the kind run included:** kind run 52478056648, FW Lite 52478067276, API 52478068969, UI 52478067150, Harmony 52478067209. At fdcafb0aa, one test commit earlier, the same but for ten tests of Harmony that numbered their own model version (fixed). `UploadReplacementFile_TooLarge_ThrowsError` passes with #300, and no longer counts as a known random failure.

Before that: b619cbe74: the first half of batch eighteen: #133, #191, #251, #254, #267, #276, #277, #282, #287, #289 to #292, #294, #296, #297, #295's older form, and tests. Written by one agent, read by nobody else. No model version, change type or migration is new. Locally: 1,244 tests of the CRDT, 1,334 of the sync with FieldWorks files, 117 sync checks (the comparison with FLEx's code and the upgrades included), 717 of FwHeadless and the server without a database (5 more need GitHub's API, which this machine can't reach), 24 seeds of the random custom field test, 1,533 unit tests of the viewer, svelte-check, eslint, 179 UI tests in Chromium of what changed. **Not tried in the running app.** All five workflows are green: FW Lite 52438175340, API 52438175342, UI 52438175348 and Harmony 52438175353 on the first attempt, no browser test needed a retry; the kind run 52438175920 on the third. Its first two attempts failed only in `UploadReplacementFile_TooLarge_ThrowsError`. **Explained, a fault on develop:** FwHeadless answers 413 while nginx is still sending the file, and the answer is cut off. #300 fixes it and goes in with the second half. **The cut-off WebKit job** of run 52419401518 never started a test: Ubuntu's package server was so slow that installing WebKit's libraries took the whole 30 minutes. More shards would not help against that; the tests of one shard take 13 to 16 minutes.

Before that: 3f596ea25: the newest #144, #256, #268, #273 and #280, and ec36698a1: CI keeps what a browser test left behind also when its retry passed. In `EntryView`, `bringBack` also covers the time until the text is on screen. All five workflows are green on the first attempt, the kind run included (52287522008, 52287522073, 52287522132, 52287522057, 52287511573), and no browser test needed a retry. So the new CI step has not had anything to keep yet. **Known limits:** while "Undo merge" waits, the page says for a moment that the word was deleted. If the browser reports its own step back more than a second late, as iOS did before, the question about discarding a recording closes by itself; the recording stays.

**The three WebKit retries of 52270966273.** Their traces were never kept, because CI kept them only for a red run. So the tests were measured on six fresh machines (branch claude/lab-webkit-late-data, run 52279750828). `new-entry-duplicates.test.ts:66` and `:76`: **explained, no fault.** The text "No similar words found" was there after 0.7 s, but it slides open, and WebKit drew its next frame only 2.9 to 6 s after the typing, so it had no height until then. As the first test on a machine it took 3.9 to 7.6 s, over the limit of 5 s on four of the six. #139 doesn't touch this. `unsaved-audio.test.ts:67`: **not explained.** A click outside brought the question in all 72 tries, and in 36 more with the page kept busy for up to 3 s (run 52280573481).

Before that: 0dc5e0791: batch seventeen: #133, #144, #268, #273, #277, #280 and the two `[combined]` fixes above. Written by one agent, read by nobody else. **Three ways to lose text fixed,** all when the answer of the backend comes late, all made to happen in Chromium first: see #133, #144 and #268. No change type, model version, migration or Harmony code changed, and the generated types are as built. Locally: 1,522 unit tests, svelte-check, eslint, 164 Playwright tests in Chromium (saving, Restore, merging, Activity, possible duplicates, Back), and the 4 C# tests of `GetEntryOutlines`. **In the real app** (web version, an example project, two windows, analytics off): text typed in a word that the other window deleted, restored, and typed on in the first moment that was possible; the same with a merge and "Undo merge"; Possible duplicates showed two new words with their reasons. All was saved as typed. Not tried: a FieldWorks project, a sync, a phone. All five workflows are green on the first attempt, the kind run included (52270966273, 52270966326, 52270966393, 52270966288, 52270960710). Three WebKit tests needed their retry, and none of them was known before: `new-entry-duplicates.test.ts:66` and `:76`, the first two tests on their machine, where "No similar words found" didn't show within 5 seconds (a slow start would explain it, not proven), and `unsaved-audio.test.ts:67`, where a click outside the dialog didn't bring the question about discarding within a minute (not looked into).

Before that: 17dbe92ef: the newest #144 and #268 and the three points above, written by one agent and read by nobody else. **In the real app, two windows on a FieldWorks project, the project file compared:** before, Restore on a word that the other window had merged failed with a raw error and changed nothing. Now the page says which word it was merged into, and so does an old link. When that word is deleted too, Restore brings the merged one back with its meaning, example and picture. After restarting the app, both say "Word not found". Locally: 124 FieldWorks tests of merging and creating, 81 of restore and merging in CRDT projects and the sync, 267 unit tests, svelte-check, eslint, 73 Playwright tests in Chromium. All five workflows are green on the first attempt, the kind run included (52246875725, 52246875693, 52246875749, 52246875780, 52246867184). **#277 at bdc38c33b is not in:** both attempts of its run are red in WebKit, in `long-select` and then in `entries-list`, the unsteady tests that #139 fixes. Its change is only in a test.

The cause of the retry of `semantic-domain-tree.test.ts:109` is known now: the test presses Ctrl+Enter before the filter box has the focus, so the key closes the list from its button and picks nothing. With that focus one second late, Chromium fails at the same line, and passes when the test waits for the focus. To fix on #261.

Before that: 76c1f5b2a: batch sixteen. All five workflows are green on the first attempt, the kind run included (52236026193, 52236026232, 52236026257, 52236026135, 52236022414). Three WebKit tests needed their retry. Two in edit-keeps-its-start.test.ts opened the wrong word, a fault of the test, fixed on #277 (bdc38c33b), which comes with the next batch. For the third, semantic-domain-tree.test.ts:109 (a domain was still there after Ctrl+Enter), no cause was known then: 30 runs in WebKit on a slowed machine passed. Locally: 1,449 unit tests, svelte-check, eslint, about 230 Playwright tests in Chromium and 94 in WebKit, 455 merge sync tests, 140 of FwHeadless (the server), 317 about media, nearby sync, migrations and model versions. No model version, migration or Harmony code changed. **Tried in the real app with two windows, on a CRDT project and on a FieldWorks project opened directly:** typing that is taken back, two fields at once, a meaning or word deleted while someone types in it, Restore, a merge while someone types and "Undo merge" (CRDT only, FieldWorks projects have none), and a draft added as a meaning to a word that is being edited. No typed text was lost in either, and the 89 custom texts of the FieldWorks project were untouched. In a FieldWorks project, a word that another window merged away is shown as deleted, and Restore then brings its meanings back a second time (fixed since). Known: a merged word's recording still replaces the first recording that somebody made for the remaining word in FW Lite meanwhile; the file stays. Before that: 5ab0d6e59, only tests: the newest #168, #224, #255 and #256, and one `[combined]` commit, a6bf776d0.

- **The speed test of history that failed twice (223 and 291 ms, limit 200) wasn't random, and the app isn't slower.** linq2db's cache of compiled queries was full, see #224. It is measured alone and with an empty cache now, and the limit stays.
- **`RandomMergeRecoveryTests` failed once at aa3d54b85** because simulated projects had no writing system files and took them from the folder that all projects of a user share. They bring their own now, as a real repository does. FwHeadless syncs one project at a time and its repositories have these files, so two syncs can't meet this there. In theory it can happen when a project gets a new writing system in the same moment as another project, or FieldWorks, replaces that one: saving then fails before anything is written, and the next save works (from reading, not tried).
- **The `[combined]` commits of batch fifteen, read by somebody else:** they are only tests. No lost data found. Three planted bugs: a second try that forgets which meaning it had sent, and a variant link that ignores that its sense can't be read, are noticed (3 tests each). Leaving out #267's second look for skipped changes right before saving is not, because with #180 the merge works on a copy that nothing arrives in.
- **CI at 5ab0d6e59:** API 52202068688, UI 52202068666, Harmony 52202068621 and the kind run 52202061870 are green on the first attempt. In FW Lite 52202068603 all .NET jobs are green on the first attempt, the history test and the random recovery included. **One job isn't green: UI tests in Chromium.** 771 tests no longer fit into its 30 minutes; it was cut off twice, after 744 and 748 had passed and none failed. Of the 27 that never ran, 24 pass locally at this commit; the other 3 (`writing-system-fonts`) need a font that this machine lacks, and passed at 9c1c60528, since when only C# has changed. Next push: two jobs instead of one. WebKit 1/4 needed a second attempt: in `add-meaning-to-existing.test.ts:64` the New Word dialog took the focus back to the word while the gloss was being filled, twice in a row ("studentkalumba" in the word field). That may be a real fault for somebody who types right after the dialog opens; not looked into yet.
- **Random merges with syncs, new seeds:** 7 seeds with 25 histories each on this code (without #180's recovery): nothing was lost. One stopped at a wrong expectation of the test: FieldWorks edited a word and deleted it before the sync, Lite had added to it, so it came back, without that edit. The fix of the test isn't in yet.

 Before that: 9c1c60528: batch fifteen: #256, #267 to #273, Harmony PR 16, and the `[combined]` parts listed above. Written by one agent, read by nobody else. The merge with #272 was made and tested by its author on the lab branch; I read how it was solved. Found on the way and fixed on the branches: a new meaning lost in a word that Lite had merged (#256), and a meaning added twice (#273). Run locally: 181 tests of swaps and merges with FieldWorks files, the random and exhaustive ones included, 88 of FwHeadless with skipped changes, interrupted swaps and pending merges, 310 of the CRDT, Harmony's 792, 1,424 unit tests of the viewer, svelte-check, eslint, the check for pending model changes (none), the generated types (unchanged), and the UI tests in Chromium of the new word dialog, drafts, links and variants. CI is green at 9c1c60528: FW Lite 52187062667, API 52187062668, UI 52187062639, Harmony 52187062697 and kind 52187054318; the .NET job of FW Lite needed a second attempt, because a speed test took 291 instead of 200 ms. At 52062316f everything was green, the kind run included, except one variant test, a real clash that is fixed since. At aa3d54b85 three jobs were red: a WebKit test of the new dialog (fixed), and two that no code change explains. `UploadReplacementFile_TooLarge_ThrowsError` lost its connection, as before. In `RandomMergeRecoveryTests` a file of writing systems was gone while liblcm copied it, because the seeds run side by side in one home folder; no C# had changed since 52062316f, where it passed

Before that: e945393b3: the fixes listed above. Written by the second reader, read by nobody else. Locally: 233 tests of merging custom fields with FieldWorks files, 103 of merging in FieldWorks projects, the CRDT tests of what changed, 365 unit tests of the viewer and 46 UI tests in Chromium. CI at e945393b3 is green: FW Lite 52123840278, API 52123840270, UI 52123840267, Harmony 52123840343, and the kind run 52123835060 on the second attempt (`UploadReplacementFile_TooLarge_ThrowsError` lost its connection in the first; nothing here touches it). The harness and the scenarios are on `claude/lab-tryout-3`.
- **Known limit, seen in a random history:** one device merges A into B and combines two meanings, and another one, offline, merges B into C and combines that meaning too. The text that the first one joined stays with the merged B. Undo shows it again. It is the same as with any text edit that somebody else's merge did not know.
- **Explained, a fault of the test harness:** one run stopped in a sync with `DeleteChange<ExampleSentence> does not support NewEntity`. It was the first run after a loop script had been stopped, whose last .NET run was still going in the same folder. Done on purpose, that gives the same error at the same word, and the sync's snapshot then holds words of the other run's history that its CRDT never had. A single run did it in none of about 300 repeats. The server can't get there: one sync at a time, and the old instance is stopped before a new one starts (`Recreate`). The harness locks its folder now.

Before that: 649edcbb2: batch fourteen: 24 branches and the `[combined]` commits listed above. Written by one agent, read by nobody else. Run locally: 482 tests of merges and custom fields with FieldWorks files, `LiveSena3Sync` and the random ones included, 424 of merging, restore, history and model versions, 316 of FwLiteShared, 411 of FwHeadless (before #224, #255, #256 and #268 came in), all of MiniLcm.Tests, 1,398 unit tests of the viewer, the UI tests of what changed in Chromium, and the checks for pending model changes. **Tried in the app** at 13276de49 (web version, a copy of the sena-3 test project, analytics off): two words with custom texts, one of them a recording, a variant on each end and a complex form were merged, looked at through an old link and in Activity, and undone. All five words were exactly as before. Not tried: a phone, a sync between two devices, playing a recording, FieldWorks. Also 34 tests of the sync simulator: merged words, a server killed at every step, and random recovery. CI is green at 649edcbb2 on the first attempt: FW Lite 52114337836, API 52114337828, UI 52114337820, Harmony 52114337839 and the kind run 52114339554.

Before that: e5b7d1d2f: tests, one method made virtual for them, and the sena-3 test project, upgraded again from develop's because it stored version 7 without `GiveBackMergedChange` (the only failure of CI on 5b0c736fe). All other saved databases here and in #224, #255 and #256 have the lists of the code. Written by one agent, read by nobody else:
- **`RandomMergeRecoveryTests`** (sync simulator) runs random merges, undos and edits through the real `SyncWorker` with #180, and stops its syncs after any number of writes, at 8 steps, in 9 ways inside of a Send/Receive, or without Lexbox. Send/Receive itself is a fake. About 210 histories in several versions of the test: no loss came from the recovery. Two failures were wrong expectations and are corrected: a comment on a word whose meaning went on to a third word, and a text that Lite changed after the merge had read FieldWorks' one (three new cases in `MergeInForkTests`, the same without an interruption). Three more ran out of memory in the test, fixed. Seven bugs planted in the recovery were all noticed, two only after the test was made stricter. Seeds 4 to 7 always run, 2 minutes for each of the two tests.
- **The older random test never stopped a sync halfway here,** only after saving: since #202 the sync calls `CreateForSync`, which the test didn't replace. Fixed. Its known failures without recovery are listed beside it.
- Locally at this code: `LiveSena3Sync`, both random tests, and 277 tests of `SyncWorker` and interrupted syncs pass. CI on e5b7d1d2f was green except for seed 7 of the new test. 0b1560b22 fixes that: the test helper asked liblcm's one static list of fields whether the project had a custom field, and beside other projects it sometimes got another project's. Only tests use that list, the product doesn't. A new test forces the clash: it failed 6 of 6 times before the fix and passes 6 of 6 after. CI on 0b1560b22 wasn't finished when this was written.

Before that: 5b0c736fe: #224 at 70d2d4242, #255 at f21f7f1e3 and #256 at 0ef0505db, with one more change type for undoing a merge (`GiveBackMergedChange`, see #224), which has a name in Activity here. An independent agent read the `[combined]` fix in `EntryRestoreService` and found no fault: both planted bugs are noticed. Locally: 431 merge sync tests, 538 merge, restore, format and upgrade tests of the CRDT, the viewer's activity tests and svelte-check. New random seeds: 11 of merges on several devices pass, 40 histories each. Of 7 with syncs, 15 histories each, 5 pass. The other two lose a meaning, at ca4b9b5c2 too: a merge that is undone after a stopped sync without #180, the known limit of #256. CI wasn't finished when this was written. Before that, with CI green: ca4b9b5c2: #255 at 9e793f9a7 and #256 at f78dfa989 (three faults of merging, see there), and the `[combined]` fix for links to a merged word in `EntryRestoreService`, read only by its author. Locally: 441 merge, restore and interrupted sync tests, and 214 merge, restore and activity tests of the CRDT. CI wasn't finished when this was written. Before that, with all workflows green: e587abf24: #256 at 5e30e6df6, which takes back the repeated undo of 02c48b5cb and fixes three faults (see #256), and a test fix for #251, whose test was the only failure at 02c48b5cb. Locally: 371 merge and custom field sync tests, 18 new cases with a server that fails or stops, 135 of the CRDT's merge tests, and 105 random histories. One of those loses a meaning (seed 4, history 13): that test undoes a merge after a stopped sync without #180, which the server doesn't do. CI wasn't finished when this was written. Before that: 1d5ede29a: batch twelve, changes to tests and CI jobs, and the `[combined]` commits for #202 with #256. Nobody but their author has read `TakeCustomTextsAlong`, `FindCustomTextsLeftBehind` and the custom texts in `MergedEntries.Find`. Before that: d48dc40f7: the newest #255 and #256, custom texts in a merge and its undo (`CustomTextMerge`, instead of `MergeSync.JoinCustomTexts`), and the random sync test writes custom texts. Written and tried by one agent: 32 new sync cases, 23 for the CRDT, about 200 random sync histories with custom texts, about 520 random histories on two devices with restores (half of them with offline work and deletes), and 7 planted bugs, of which 4 were noticed; two more have a test now, one was in a condition that wasn't needed and is gone. Nobody else has read it.
**Worth more review:** medium: `FindCustomTextsLeftBehind`, because it guesses from the history whether a merge forgot a text. For the rest, review the single pull requests; only the commits starting with `[combined]` are new.

https://claude.ai/code/session_01AM78WDnWhtdCdzw33BnJhS


