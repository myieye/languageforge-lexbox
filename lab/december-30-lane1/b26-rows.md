Rows to add to the table of #149 (behind #354):

| Pull request | Branch                                                                                             | Commit    |
| ------------ | -------------------------------------------------------------------------------------------------- | --------- |
| #355         | `claude/add-words-two-windows`                                                                     | aaa22cd02 |
| #356         | `claude/save-word-at-once`                                                                         | e2e42c6b1 |
| #357         | `claude/say-merge-refused`                                                                         | 8a4c2328b |
| #358         | `claude/view-form-keeps-changes`                                                                   | 3dc5a98be |
| #359         | `claude/bold-keeps-sidebar`                                                                        | 48a721adb |
| #360         | `claude/notification-beside-menu`                                                                  | e82e1ffdd |
| #361         | `claude/word-shown-as`                                                                             | 7b9730f36 |
| #362         | `claude/faster-link-lookups`                                                                       | c01817a14 |
| #363         | `claude/faster-review-list`                                                                        | 26567730e |
| #364         | `claude/late-popstate`                                                                             | 0a16de2bd |
| #368         | `claude/task-shows-word`                                                                           | 662712024 |
| #369         | `claude/moved-translation`                                                                         | 2a6e82aea |
| #370         | `claude/first-stays-first`                                                                         | 3ffb37634 |
| #371         | `claude/moved-into-deleted`                                                                        | a26c108e1 |
| #377         | `claude/text-direction`                                                                            | 8f9cdacbe |
| #379         | `claude/photo-and-sound-in-list` (cherry-picked in `claude/lab-lost-people`)                       | 7b4ef144c |
| #380         | `claude/history-of-meanings` (cherry-picked in `claude/lab-lost-people`)                           | d4ec076c9 |
| #381         | `claude/lite-words-on-dashboard`                                                                   | ee0c1d392 |
| #382         | `claude/add-meaning-in-page`                                                                       | f720ddba7 |
| #383         | `claude/room-between-items`                                                                        | 2c7ce22a8 |
| none         | `claude/lab-batch26-lane2` (lane 2 and 3 of this batch, with `claude/lab-batch26-lane3` 2d912b84a) | 472efdadd |
| none         | `claude/lab-reader25` (the second read of batch 25)                                                | 6e8e2cf96 |
| none         | `claude/lab-ci25` (what CI found in batch 25)                                                      | 8fd9eb162 |
| none         | `claude/lab-restore-late-on-everything` (#143 and what is on it)                                   | d95a1b961 |
| none         | `claude/lab-tryout-25` (#377 and the scripts of the try-out)                                       | ea6beafd5 |
| none         | `claude/lab-old-rewrites` (the newest #293 here, and what older builds keep of each change)        | 58d406f79 |
| none         | `claude/lab-lost-people` (#379 to #382 and the newest #303, #329, #341)                            | 4fa5bd68d |
| none         | `claude/lab-lost-text` (#383, and a restored version that takes out a custom text)                 | 2247bc97b |
| none         | `claude/lab-reader-three` (the second read of #293, #308 and #383)                                 | 460080e22 |
| none         | `claude/lab-batch26` (this state)                                                                  | 0f5bfe3a7 |

Rows whose commit changes:

| Pull request | Branch                                     | Old       | New       |
| ------------ | ------------------------------------------ | --------- | --------- |
| #117         | `claude/count-pos-edits-in-sync`           | 635b2fa23 | 14b9bbd26 |
| #131         | `claude/translation-ids-on-create`         | 074b63015 | a8c117060 |
| #133         | `claude/save-path`                         | 48f0c71a4 | 13333104f |
| #143         | `claude/restore-entry`                     | 4474dddec | 78d969a04 |
| #144         | `claude/restore-entry-screens`             | 259d78250 | 01b13aaae |
| #167         | `claude/drafts-in-dialogs`                 | e03f73769 | 161cd8751 |
| #185         | `claude/changed-by-others`                 | 61a859286 | 546d4156d |
| #191         | `claude/letter-bar`                        | ?         | 04629cfff |
| #195         | `claude/link-display-variants`             | 7998f1cf0 | 00105b1c5 |
| #222         | `claude/custom-fields-3-sync`              | df3394639 | 36e0a9df1 |
| #226         | `claude/renumbered-word`                   | dce58c349 | 7d05b4476 |
| #231         | `claude/restore-in-history`                | a50b0ddee | a4010ec2f |
| #242         | `claude/keep-unsent-recordings`            | 5a03fdcce | f119a126e |
| #251         | `claude/audio-in-fields`                   | 492136de7 | bd9d7deb8 |
| #264         | `claude/sync-mutation-tests`               | c0c1bab2f | c97861bb5 |
| #268         | `claude/merge-4-screens`                   | ?         | 1188d30e6 |
| #270         | `claude/activity-author-names`             | 76fc3653e | b5d497ef0 |
| #277         | `claude/edit-keeps-its-start`              | 0540432fa | da0776768 |
| #287         | `claude/senses-without-pos-get-msa`        | dadddf0d6 | d7b685639 |
| #288         | `claude/merge-dynamic`                     | 584afe219 | 28b036a8c |
| #292         | `claude/derivation-step-like-flex`         | 96ec7267f | 9224b9e44 |
| #293         | `claude/homograph-dynamic`                 | 30f74964a | 7527ab998 |
| #298         | `claude/merge-dynamic-screens`             | 6ab4ef9ce | 02dd48a63 |
| #302         | `claude/restore-version`                   | b6d4eabc8 | 78ac0e1d2 |
| #303         | `claude/custom-fields-4-screens`           | e7efe2fff | 82ded8e38 |
| #304         | `claude/reviewed-mark`                     | c3a862e4d | eda7bb095 |
| #305         | `claude/recorded-word-names`               | cf4f79074 | 249858f7f |
| #308         | `claude/subsenses-read-only`               | 4ecc45c59 | 2d7a261da |
| #314         | `claude/custom-field-targets`              | 8ed1535ac | 19f7a4b16 |
| #316         | `claude/lab-add-words-on-everything`       | 68a83aec9 | 7a8516a20 |
| #319         | `claude/merge-dynamic-keeps-text-analyses` | 1398feb4e | bc4c3c011 |
| #320         | `claude/live-update-older-change`          | ea34a870e | c8bf5691d |
| #325         | `claude/restore-custom-fields`             | b9cd4f367 | adeac1156 |
| #329         | `claude/allomorphs-add`                    | 2b21919cc | a8d75fc28 |
| #341         | `claude/view-read-only-screens`            | 807ec59cc | 9bf0707dd |
| #342         | `claude/merge-with-deleted-list-item`      | 895e9e6a3 | 6413e7448 |
| #344         | `claude/pods-migrate-one-at-a-time`        | ac38a09de | 237a16dae |
| #351         | `claude/keyboard-only`                     | eafb65089 | 0756965ae |
| #352         | `claude/keyboard-word-list`                | 32f64d403 | 693daa3f3 |

Newer than this batch and not in it: #132 (230ccdb68), #198 (73e2bb730), #309 (86df86d9f).
