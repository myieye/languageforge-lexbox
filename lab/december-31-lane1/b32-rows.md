Rows to add to the table of #149:

| Pull request | Branch | Commit |
| --- | --- | --- |
| #403 | `claude/recording-dialog-read-only-look` | 007b20e9b |
| #404 | `claude/activity-pictures-by-name` | 57ca5c761 |
| #405 | `claude/faker-mixes-up-types` | b33d0b869 |
| #406 | `claude/restore-meaning` | 8f1d13697 |
| #408 | `claude/fwdata-one-edit-at-a-time` | 486e18f5a |
| #409 | `claude/fwdata-read-between-edits` | 1ab942e60 |
| #410 | `claude/local-api-save-before-answer` | 36c12909e |
| #413 | `claude/activity-names-in-project-order` | 6d891e62f |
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
| none | `claude/lab-batch32` (this state) | 7c8ef3323 |

Rows whose commit changes:

| Pull request | Branch | Old | New |
| --- | --- | --- | --- |
| #144 | `claude/restore-entry-screens` | 01b13aaae | 96fbe1748 |
| #157 | `claude/part-of-speech-edit` | 9cb80c43a | a94b1df60 |
| #167 | `claude/drafts-in-dialogs` | 03571e2bb | a841fe354 |
| #185 | `claude/changed-by-others` | 0ab316dca | ac2bf9b91 |
| #186 | `claude/comments-mark-read` | 46df0cbf7 | b3d3cf58b |
| #228 | `claude/api-errors` | f29dcfd44 | 61ba72f19 |
| #296 | `claude/refuse-reused-ids` | 886562888 | 671a85670 |
| #298 | `claude/merge-dynamic-screens` | cfb1e2251 | 8fa7eeb49 |
| #302 | `claude/restore-version` | 78ac0e1d2 | 22e8884c9 |
| #308 | `claude/subsenses-read-only` | 2d7a261da | 17b276449 |
| #309 | `claude/reviewed-mark-screens` | 86df86d9f | d0ff402d8 |
| #314 | `claude/custom-field-targets` | 19f7a4b16 | 4e46a69a0 |
| #352 | `claude/keyboard-word-list` | 693daa3f3 | e826c904c |
| #354 | `claude/comment-on-meaning` | 129ef4ed1 | 095fdeb83 |
| #365, #373, #374, #375 | `claude/word-list-only` | #365 bdcfe7eeb, #374 698504465, #375 1661b77e4 | #365 8b80e4d0f, #373 79d20d9f2, #374 2989a0c09, #375 a970657ea |
| #380 | `claude/history-of-meanings` | ed4b0c669 | 122d845fb |
| #390 | `claude/typed-while-word-is-saved` | 65157952c | 400784583 |
| #399 | `claude/save-names-its-start` | 937e5963a | 87e160d08 |
| #400 | `claude/keep-typed-when-turned` | 705f20e26 | a97e3cb5b |

#352 is here at its newest code commit, not at its newest merge (189bdc1fc). The tips of #365, #373 and #374 are inside #375's: 8b80e4d0f, 79d20d9f2 and 2989a0c09. Their newest commits, and those of #186, #354, #390 and #400, only bring #399 up and change nothing here.
