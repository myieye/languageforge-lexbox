Rows to add to the table of #149 (behind #320):

| Pull request | Branch                                                                         | Commit    |
| ------------ | ------------------------------------------------------------------------------ | --------- |
| #328         | `claude/allomorphs-show`                                                       | 90e5503f1 |
| #329         | `claude/allomorphs-add`                                                        | 2b21919cc |
| #323         | `claude/device-language`                                                       | ebd4e46be |
| #327         | `claude/whats-new`                                                             | 5fc8dfbaf |
| #319         | `claude/merge-dynamic-keeps-text-analyses`                                     | 1398feb4e |
| #321         | `claude/custom-field-search`                                                   | 02ef142a8 |
| #331         | `claude/start-without-fieldworks`                                              | 2eb459906 |
| #336         | `claude/plugin-write-approval`                                                 | 26fa6473a |
| #311         | `claude/return-after-registering`                                              | 59430506e |
| #312         | `claude/return-from-confirmation-mail`                                         | 6acde955d |
| #315         | `claude/lab-sharing-links-server`                                              | 7e1a40dbc |
| #317         | `claude/lab-sharing-links-pages`                                               | 58b69c53a |
| #332         | `claude/button-labels`                                                         | 2288a4fcc |
| #324         | `claude/unreadable-fwdata`                                                     | acabbae25 |
| #325         | `claude/restore-custom-fields`                                                 | a2d239cbe |
| #326         | `claude/long-word-preview`                                                     | 91c910d85 |
| #322         | `claude/comments-panel-narrow`                                                 | 10dea526b |
| #342         | `claude/merge-with-deleted-list-item`                                          | 895e9e6a3 |
| #344         | `claude/pods-migrate-one-at-a-time`                                            | 5548ff39a |
| none         | `claude/lab-batch24-lane2` (how these fit the rest)                            | 6ea9c3694 |
| none         | `claude/lab-batch24-lane3`                                                     | 7e1615464 |
| none         | `claude/lab-restore-reversal-on-everything` (#233 with restoring)              | 4ea776e9a |
| none         | `claude/lab-reader24` (second reader: fixes and tests)                         | 97ffb7fe9 |
| none         | `claude/lab-batch24-final` (this state)                                        | ed81b7891 |
| none         | `claude/lab-tryout-22` (a tester's data fixes with the merging branches below) | f57601ae0 |
| none         | `claude/lab-cf-loss`                                                           | 7d5e011db |

Rows whose commit changes:

| Pull request | Branch                               | Old       | New       |
| ------------ | ------------------------------------ | --------- | --------- |
| #164         | `claude/concurrent-fwdata-loads`     | c6b107098 | 149e53139 |
| #193         | `claude/morph-type-same-family`      | 5b6ac5a5b | 6cce0986a |
| #288         | `claude/merge-dynamic`               | 6271fb140 | e193f969e |
| #293         | `claude/homograph-dynamic`           | a2157473a | 0993d48bf |
| #298         | `claude/merge-dynamic-screens`       | a2ced5211 | 013c06661 |
| #316         | `claude/lab-add-words-on-everything` | 025d501a7 | 063233af5 |
| #308         | `claude/subsenses-read-only`         | f4f4a7669 | 0e0dc02d7 |
| #111         | `claude/sense-pos-shared-msa`        | ca6ab1503 | 139cc46d1 |
| #171         | `claude/keep-msa-of-moved-sense`     | 7138548d3 | d685a40d8 |
| #243         | `claude/moved-sense-keeps-form`      | ddf3122b9 | 13c5bc353 |
| #233         | `claude/reversal-2-sync`             | 53e92bbf5 | 073a48b3e |
| #310         | `claude/reversal-3-screen`           | 10409a453 | 7dd84b2de |

Newer than this batch and not in it: #344 (ac38a09de, the same fix as here), #243 (8d253aad4, only a test), #302 (57d9fdbbc), #325 (c1822a4cd), #308 (b11fab784), `claude/lab-tryout-22` (40f657926).

There is no #313 (it isn't a pull request).
