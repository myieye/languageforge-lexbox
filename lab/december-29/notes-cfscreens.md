# Notes: custom field screens (cfscreens)

Branch claude/custom-fields-4-screens, worktree /home/user/wt/cfscreens. Base: #222 (4f9ad99a5) + #134/#135 (merged clean).
The five warnings about the earlier trial aren't written out in tracker.md (only a mention in lane 2's list), so I read the trial itself.

## Design
- Views: an id is `custom-<definition id>` (permanent choice 7; the trial used the bare id, which CSS can't take as grid area either).
- ViewService puts the project's text fields into each view's entry/sense/example fields, after the built-in ones. So diff, dialogs and
  the editor get them from the place where they already look. One service holds the definitions and fetches them again after a sync.
- Defaults (ux-expert, Dec 29): Classic shows all; Lite shows a field only on the word, meaning or example that has text in it, and
  keeps it on screen until one leaves that object; existing custom views show none until ticked; a new custom view starts with all ticked.
- Order: built-in fields keep their fixed order. Ticked custom fields can be moved among themselves; the order is the order of the ids
  in the view, which means nothing for built-in ids today. No new stored format. Placing them between built-in fields would need a flag.
- New word dialog: ux-expert said "never". The task says "where the view asks for it", so: only a custom view that ticks a field shows it there.
- Dictionary preview: no. Note and literal meaning aren't there either, and text without a label would read as part of the definition.
- Not text: named once in the view form as "Only in FieldWorks". Text not synced yet: a disabled checkbox with a hint. Never an empty box.
- Single text: always shown in its own language, also when the view hides that language, because typing would replace it unseen.
  Read-only if the project doesn't list the language.
- FieldWorks projects opened directly: switch reading on (FwDataBridgeConfig.ReadCustomFieldValues).

## What could break
Tests are in frontend/viewer/tests/ui/custom-fields.test.ts (PW), src/lib/views/custom-fields.test.ts and others (unit).
| Risk | Test or reason |
| --- | --- |
| 1 Single text looks empty because the view hides its language | PW, unit |
| 2 Single text whose first part changes language | unit (withText) |
| 3 Field deleted in FieldWorks while typing | PW, and the real app through a folder sync |
| 4 Remote change in another language of the field, or of a single text, while typing | PW, two tests |
| 5 Definition here, texts later | PW. Without a definition the field isn't shown and nothing is written |
| 6 Rename while typing | PW |
| 7 The form drops ids of deleted or unknown fields | PW, unit |
| 8 customFields null | PW |
| 9 Lite: clearing removes the field under the cursor | PW |
| 10 Unknown kind, number, list, date | unit, PW |
| 11 Read-only role | PW |
| 12 New word with custom text | PW, real app. New meaning dialog: PW. New example dialog: only by reading |
| 13 History says "No visible changes" or shows an id | story, unit, real app |
| 14 Restore of a deleted word | real app |
| 15 FieldWorks projects: speed, empty elements | 5,002 words: 0.25 s to 0.45 s; #203 has the test for the file, now with the default on |
| 16 View with only custom meaning fields | PW |
| 17 Same label twice | the form shows FieldWorks's internal name; no test |
| 18 Older app edits a view | drops the ids before #134; no text lost |

## Found while trying it
- A sync through a folder publishes no SyncEvent, so the fields stayed old: new CustomFieldsChangedEvent.
- While Svelte removes a component, deriveds still give the old value. CustomFieldService.exists is therefore not reactive.
- The reorderer hands back proxies of objects, so it gets ids.
- A demo label that contains the name of a built-in field breaks other tests ("Research note" matched "Note").

## In claude/lab-cf-screens-on-everything (on lab-batch19 840f886a2)
- The new word dialog's "add the meaning to an existing word" now lists custom texts that are left out.
- useCustomFieldDefinitions uses CustomFieldService, so there is one list.
- merge-words.test.ts clears the demo's fields first; restore-version.test.ts uses a real demo field.
- Known limit: a single text typed offline in one language, while another language came from elsewhere, is refused after the connection is back; the message gives the text.

## Open
- CI results of both branches (started, not read).
- Filter, search, restoring an older version: see the pull request on how they would fit.
- Not tested: real Lexbox, FieldWorks, phone, screen reader, recordings in custom fields.
- Tools outside git: backend/FwLite/CfLab and frontend/viewer/tryout in the worktree (excluded, throwaway).
