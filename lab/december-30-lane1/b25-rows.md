Rows to add to the table of #149 (behind #342):

| Pull request | Branch                                                                           | Commit    |
| ------------ | -------------------------------------------------------------------------------- | --------- |
| #333         | `claude/default-view`                                                            | 7f32f86f0 |
| #334         | `claude/default-view-screens`                                                    | 2fff04643 |
| #337         | `claude/circumfix-parts-like-flex`                                               | 1f87a6f90 |
| #338         | `claude/link-names-other-language`                                               | 366eba3fb |
| #340         | `claude/view-read-only`                                                          | 9d18279b1 |
| #341         | `claude/view-read-only-screens`                                                  | 807ec59cc |
| #343         | `claude/special-letters`                                                         | cc6d8fd22 |
| #345         | `claude/undo-in-rich-text`                                                       | b4b37ccbd |
| #346         | `claude/first-start`                                                             | aa631eae2 |
| #347         | `claude/focus-after-delete`                                                      | 9e8829479 |
| #348         | `claude/lost-access-notice`                                                      | 41e7a9e1b |
| #350         | `claude/typed-field-above-button`                                                | f86168303 |
| #351         | `claude/keyboard-only`                                                           | eafb65089 |
| #352         | `claude/keyboard-word-list`                                                      | 32f64d403 |
| #353         | `claude/open-faster`                                                             | dc3afba6e |
| #354         | `claude/comment-on-meaning`                                                      | 7a93c7e26 |
| none         | `claude/lab-batch25-lane1` (#308, #143, #347 and the tries of batches 22 and 23) | c9e818f1a |
| none         | `claude/lab-batch25-lane3` (how the views, letters and keyboard fit the rest)    | 1633a7d6a |
| none         | `claude/lab-lost-access-on-everything` (#348)                                    | 09c6bd833 |
| none         | `claude/lab-comment-on-meaning-on-everything` (#354)                             | 8e525fb2c |
| none         | `claude/lab-small-faults` (small faults of the combined branch)                  | 56de90895 |
| none         | `claude/lab-formats-2` (final formats, with the audit of all stored formats)     | 498dd7c28 |
| none         | `claude/fix-merged-subsense-place` (part of #288 now)                            | 607e30688 |
| none         | `claude/lab-tryout-23`                                                           | e33a13c42 |
| none         | `claude/lab-batch25` (this state)                                                | 5f0d5495a |

Rows whose commit changes:

| Pull request | Branch                               | Old       | New       |
| ------------ | ------------------------------------ | --------- | --------- |
| #111         | `claude/sense-pos-shared-msa`        | 139cc46d1 | cdf08810f |
| #143         | `claude/restore-entry`               | 1411f0466 | 4474dddec |
| #144         | `claude/restore-entry-screens`       | 1efa1299e | 259d78250 |
| #171         | `claude/keep-msa-of-moved-sense`     | d685a40d8 | 142f96ef8 |
| #180         | `claude/atomic-sync-3-merge-in-fork` | 18c84a530 | b11171f67 |
| #202         | `claude/custom-fields-1-storage`     | 3bb92601d | 47bf9ad4d |
| #203         | `claude/custom-fields-2-fwdata`      | 548022556 | 20c346432 |
| #222         | `claude/custom-fields-3-sync`        | 4f9ad99a5 | df3394639 |
| #231         | `claude/restore-in-history`          | 5d3994e45 | a50b0ddee |
| #243         | `claude/moved-sense-keeps-form`      | 13c5bc353 | 8d253aad4 |
| #261         | `claude/semantic-domain-tree`        | ede713b36 | bae0b7de6 |
| #274         | `claude/picker-filter-while-loading` | f2f325adc | d49a1e7a3 |
| #288         | `claude/merge-dynamic`               | e193f969e | 584afe219 |
| #293         | `claude/homograph-dynamic`           | 0993d48bf | 30f74964a |
| #298         | `claude/merge-dynamic-screens`       | 013c06661 | 6ab4ef9ce |
| #302         | `claude/restore-version`             | 4ec82ced7 | b6d4eabc8 |
| #303         | `claude/custom-fields-4-screens`     | 3ca045289 | e7efe2fff |
| #304         | `claude/reviewed-mark`               | 28356be51 | c3a862e4d |
| #308         | `claude/subsenses-read-only`         | 0e0dc02d7 | 4ecc45c59 |
| #309         | `claude/reviewed-mark-screens`       | 9830db34c | ab9e41e4b |
| #310         | `claude/reversal-3-screen`           | 7dd84b2de | 1a146cf96 |
| #314         | `claude/custom-field-targets`        | 0cd79fd17 | 8ed1535ac |
| #316         | `claude/lab-add-words-on-everything` | 063233af5 | 68a83aec9 |
| #321         | `claude/custom-field-search`         | 02ef142a8 | 9627f31b5 |
| #325         | `claude/restore-custom-fields`       | a2d239cbe | b9cd4f367 |
| #344         | `claude/pods-migrate-one-at-a-time`  | 5548ff39a | ac38a09de |

Newer than this batch and not in it: #117 (14b9bbd26), #191 (04629cfff), #287 (d7b685639), #292 (9224b9e44), #351 (0756965ae), #352 (e96eb35d8).
