# texts39: corrections of the texts, January 1

- Lab: claude/lab-texts-36 (worktree /home/user/wt/texts), cut from claude/lab-batch36-lane2 a78e89b32. Commits: guide ae79dcdb4, backend 056a72ba1, app + lexbox.org + catalogs dbda3ddb7, home screen and tests 7dbca2dd5, two tests d5a61dff5, merge of lab-batch36-lane2 00c40e239: c99882f93 (head, pushed).
- CI: Fork UI 53079932375 and Fork API 53079929911 green on dbda3ddb7. Fork FwLite 53081760812 (7dbca2dd5) was cancelled for the batch; before that green: i18n check, chromium 2/3, webkit 5/8; red: webkit 8/8, two tests, fixed in d5a61dff5. So most UI tests, WebKit and the sync checks have not run on this head.
- Not proven by a test: the longer message of a failed first download (81), the announcements for screen readers (55).
- Translations: claude/corrected-translations (worktree /home/user/wt/trans), draft pull request #424 on develop. 297 translations, checked by /tmp/run/texts39/trcheck.py. 75 "medium" ones left out.
- On the lab branch also: 12 or 13 translations per language that a rewording had dropped, and about 25 corrections of messages that don't exist on develop (they can't be in #424). The rest of #424 is not on the lab branch.
- 65: #190 didn't cure it. 66: still wrong too. Both done.
- Comments for translators: all 57 rows are in, plus own ones for new texts.

## Open
- None of this is on the single pull requests. The table says where each belongs.
- 84 added FullDevice to the view of a Wi-Fi sync (backend, generated type).
- 100: lab-notes/docs-by-feature.md, table "To bring back when a switch goes", needs the line about invite links (text in texts-corrections.md). Also there: change the guide back when RepeatFieldWorksMergesInCrdt goes on (125).
- Screenshots of the docs still show old words (Word list, "reviewed it, May 4"). Regenerate with "task docs:screenshots".
- The release note of 88 (projects reset before this server version) is no longer needed: 91abf6168 notices them.
- es, fr and ko of lexbox.org lack the two new invite texts, like the other 73.
- 84 and 81 need a look on real devices: full phone, connection lost during a first download.

## Table
| No | Imp. | Pull request | State |
| --- | --- | --- | --- |
| 1 | A | #133 (claude/save-path) | done |
| 2 | A | #133 (claude/save-path) | done |
| 3 | B | #373 (claude/add-words-late-answers) | done |
| 4 | B | #332 (claude/button-labels) | done |
| 5 | B | #400 (claude/keep-typed-when-turned) | done |
| 6 | C | #354 (claude/comment-on-meaning) | left out: C; the extract script first has to tell msgctxt apart (8 lines), and the shared comment names both uses |
| 7 | B | #149 | by code + test |
| 8 | B | #329 (claude/allomorphs-add) | done |
| 11 | C | #332 (claude/button-labels) | done |
| 12 | C | #400 (claude/keep-typed-when-turned) | by code |
| 13 | C | develop | by code |
| 14 | A | #332 (claude/button-labels) | done |
| 15 | A | #332 (claude/button-labels) | left out: the note says "except allomorphs" since 6247d4f06, so it is true now |
| 16 | A | #332 (claude/button-labels) | left out: as 15 |
| 17 | B | #332 (claude/button-labels) | left out: the FAQ says "except allomorphs" now |
| 18 | B | #332 (claude/button-labels) | left out: as 17 |
| 19 | C | #143 (claude/restore-entry) | left out: C; a feature with real logic in EntryRestoreService, not a text |
| 20 | C | #332 (claude/button-labels) | by code + test |
| 21 | C | #332 (claude/button-labels) | done |
| 24 | B | develop | done |
| 25 | B | develop | done |
| 26 | B | #149 | done |
| 27 | B | develop | done |
| 29 | C | #332 (claude/button-labels) | by code |
| 30 | C | #195 (claude/link-display-variants) | by code |
| 32 | C | #232 (claude/exact-time-tap) | done |
| 33 | C | #232 (claude/exact-time-tap) | done |
| 35 | C | #332 (claude/button-labels) | done |
| 36 | C | develop | by code |
| 38 | C | develop | left out: C; a new sync status in backend, generated types and three views. SyncService has the clear text for the commonest case (75) |
| 39 | B | #331 (claude/start-without-fieldworks) | done |
| 40 | B | #372 (claude/project-link-opens-app) | done |
| 41 | B | #218 (claude/home-screen) | done |
| 42 | B | #331 (claude/start-without-fieldworks) | text in the delete dialog, and no "Only on this device" in the list, + test |
| 43 | C | #331 (claude/start-without-fieldworks) | done |
| 44 | B | #276 (claude/media-over-wifi) | by code + test |
| 45 | B | #173 (claude/sync-dialog-without-server) | done |
| 46 | C | #372 (claude/project-link-opens-app) | done |
| 47 | C | #372 (claude/project-link-opens-app) | done |
| 48 | C | #372 (claude/project-link-opens-app) | done |
| 49 | C | #372 (claude/project-link-opens-app) | done |
| 50 | C | #172 (claude/media-upload-result) | done |
| 52 | C | develop | by code |
| 53 | A | #374 (claude/add-words-windows-only) | done + name of a word without text + tests |
| 54 | B | #365 (claude/add-words) | done |
| 55 | B | #365 (claude/add-words) | by code, no test |
| 56 | B | #149 | done |
| 58 | C | #351 (claude/keyboard-only) | by code |
| 59 | C | #351 (claude/keyboard-only) | by code |
| 60 | C | #343 (claude/special-letters) | by code |
| 61 | C | #375 (claude/word-list-only) | done |
| 62 | C | #373 (claude/add-words-late-answers) | done |
| 63 | B | develop | by code + test |
| 64 | C | develop | done + test |
| 65 | A | develop | by code + test. #190 cured the cards, not the row: it still counted words without meanings |
| 66 | B | #384 (claude/small-faults-of-tryout) | by code + test. Still wrong in today's code |
| 67 | C | #363 (claude/faster-review-list) | by code + test |
| 68 | B | #334 (claude/default-view-screens) | done |
| 69 | C | #363 (claude/faster-review-list) | by code + test |
| 71 | C | #310 (claude/reversal-3-screen) | by code |
| 72 | C | #363 (claude/faster-review-list) | done |
| 73 | C | #363 (claude/faster-review-list) | done |
| 75 | A | #267 (claude/keep-unreadable-changes) | text + the line of code + test |
| 76 | B | #180 (claude/atomic-sync-3-merge-in-fork) | done |
| 77 | B | #180 (claude/atomic-sync-3-merge-in-fork) | done |
| 78 | B | #222 (claude/custom-fields-3-sync) | done + exception type of its own |
| 79 | C | #222 (claude/custom-fields-3-sync) | done, same exception type |
| 80 | C | #180 (claude/atomic-sync-3-merge-in-fork) | by code + test |
| 81 | B | #122 (claude/fail-unsynced-download) | done, failure is told apart by its words on both sides, no test for the longer toast |
| 82 | B | #149 | by code + test |
| 83 | C | develop | by code + test |
| 84 | B | #276 (claude/media-over-wifi) | by code + tests (new FullDevice) |
| 85 | C | #332 (claude/button-labels) | done |
| 86 | C | #375 (claude/word-list-only) | done |
| 87 | A | #214 (claude/refuse-older-backup) | done, true since #214 and 91abf6168 |
| 88 | A | #214 (claude/refuse-older-backup) | done, true since #214 and 91abf6168 |
| 89 | A | #214 (claude/refuse-older-backup) | done; the section "A repo that was reset" has what 91abf6168 added |
| 90 | B | #378 (claude/project-link-mails) | by code, two more texts |
| 92 | B | develop | done |
| 93 | B | develop | by code + test |
| 94 | C | #214 (claude/refuse-older-backup) | done |
| 95 | C | develop | by code |
| 96 | C | #378 (claude/project-link-mails) | done |
| 97 | C | #378 (claude/project-link-mails) | done |
| 98 | C | #378 (claude/project-link-mails) | done |
| 99 | C | #156 (claude/sync-says-what-was-sent) | done |
| 100 | C | develop | left out: only a line for lab-notes, belongs to ProjectLinks; see Open |
| 101 | B | #394 (claude/user-guide-link) | done |
| 102 | B | #149 | done |
| 103 | B | #334 (claude/default-view-screens) | done |
| 104 | B | #186 (claude/comments-mark-read) | done |
| 105 | B | #375 (claude/word-list-only) | done |
| 106 | B | #375 (claude/word-list-only) | done |
| 107 | B | #303 (claude/custom-fields-4-screens) | done |
| 108 | C | #332 (claude/button-labels) | done |
| 109 | C | #174 (claude/semantic-domain-search) | done |
| 110 | C | #343 (claude/special-letters) | done |
| 111 | B | #332 (claude/button-labels) | done |
| 112 | B | #400 (claude/keep-typed-when-turned) | done; the sentence about phones (46aa4e08c) stays behind it |
| 113 | B | #149 | done, with the phones |
| 114 | A | #133 (claude/save-path) | done |
| 115 | B | develop | done |
| 116 | B | develop | done |
| 117 | C | develop | done |
| 118 | B | #156 (claude/sync-says-what-was-sent) | done |
| 119 | C | develop | done |
| 120 | B | #149 | done |
| 121 | C | #173 (claude/sync-dialog-without-server) | done |
| 122 | C | #348 (claude/lost-access-notice) | done |
| 123 | C | #332 (claude/button-labels) | done |
| 124 | C | #332 (claude/button-labels) | done |
| 125 | A | #332 (claude/button-labels) | main passage was cured already by other words (guide says "don't choose Restore"); added the bullet in the FAQ |
| 126 | B | develop | done |
| 127 | B | #149 | done |
| 128 | C | develop | done |
| 129 | C | develop | done |
| 130 | B | #193 (claude/morph-type-same-family) | done |
| 131 | B | #149 | done |
| 132 | B | #303 (claude/custom-fields-4-screens) | done |
| 133 | B | #303 (claude/custom-fields-4-screens) | done |
| 134 | B | #303 (claude/custom-fields-4-screens) | done |
| 135 | B | #303 (claude/custom-fields-4-screens) | done |
| 136 | C | #149 | done |
| 137 | B | #375 (claude/word-list-only) | done |
| 138 | B | #375 (claude/word-list-only) | done |
| 139 | B | #375 (claude/word-list-only) | done |
| 140 | B | #375 (claude/word-list-only) | done |
| 141 | B | #375 (claude/word-list-only) | done |
| 142 | B | #375 (claude/word-list-only) | done |
| 143 | B | develop | done |
| 167 | B | #372 (claude/project-link-opens-app) | done |
| 168 | C | #400 (claude/keep-typed-when-turned) | done |
| 169 | B | #365 (claude/add-words) | done |
| 170 | B | #365 (claude/add-words) | done |
| 171 | C | #149 | done |
| 172 | C | #149 | done |
