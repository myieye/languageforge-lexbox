# Search and filter for text custom fields (branch claude/custom-field-search, worktree /home/user/wt/cfsearch)
Checked Dec 29: no branch or PR on the fork does this. Known gap in TEN.md.

## Base
#303 (claude/custom-fields-4-screens) + merge of #162 (claude/list-state), which holds #124 to #127. #127 is the least for the search; #162 because it rewrote the filter state (ListQuery) and has the list of active filters: a custom field filter without a chip there would be on without being named.

## Design
- **Search:** a new flag ExtraSearchFields.CustomFields, part of All. A new column CustomFields in EntrySearchRecord (all writing systems but audio), like Example. Results rank with the example matches (last tier). New migration recreates the table empty, RegenerateIfMissing refills it on open, as #125 does.
- **Filter:** three Gridify maps CustomFields[id], Senses.CustomFields[id], Senses.ExampleSentences.CustomFields[id]. One value per object: its texts joined with the separator, as for translations. A recording counts as "not empty" but its file name can't be found.
- A field that is unknown, of another class, not text or not synced: the filter finds nothing, never "empty". The screen doesn't offer it and ignores a filter on a deleted one.
- **Screen:** custom fields are more choices in the existing "Specific field" filter. Obvious extension, so no ux-expert.

## Risks (written before coding)
| # | Risk | Answer |
|---|---|---|
| 1 | Migration loses or never fills the table | SearchIndexUpgradeTests for the new step, incl. from before #125 |
| 2 | Refill runs twice or takes long | count of refills test/log; measured at 20,000 |
| 3 | An older app writes rows without the column | null column -> rebuilt; test |
| 4 | Index goes stale: edit of a custom text on entry, sense, example; definition deleted; undo/restore; sync | index tests per class and for field deletion |
| 5 | CRDT and FwData differ (writing systems, audio, single texts, folding, order) | one conformance test base run by both |
| 6 | "Empty" for fields whose values aren't synced, deleted ones, wrong class | conformance test + CRDT test |
| 7 | Deleted field in use breaks the list | Playwright and unit test |
| 8 | Reload drops or misapplies the filter | unit test + Playwright |
| 9 | Core search ranks or finds differently | bm25 weight 0; existing QueryEntry and extra field tests |
| 10 | Slower search, list, save; larger file | measured before and after |
| 11 | Tasks, saved views | filter strings of tasks unchanged, existing tests; views aren't touched |
| 12 | Stored types, change types or model versions change | none touched; model snapshot and regression tests |
| 13 | A filter is on without being named | chip test |
| 14 | FwData slow: field ids looked up per object | looked up once per query; measured |

## State, Dec 29, 23:15 UTC
Built and pushed at 0c3a960a8, draft PR 321 on claude/custom-fields-4-screens. Read after the merge commit addfe82b5. Fork FwLite, Fork UI and Fork API started by hand, not waited for.
- Risks 1, 3 to 8, 13: tests. 2: not measured, reason from the code (rebuild fills all columns, the later check finds nothing missing). 9: existing QueryEntry, extra field and list tests. 10, 14: measured (numbers: PR, raw: /tmp/run/cfs-perf.txt). 11: nothing touched, no new test. 12: model snapshot test, no types touched.
- Real app (FwLiteWeb, sena-3 imported and direct): 9 filters give the same counts, 2 searches the same results. Scripts: /tmp/run/cfs-web.sh; Playwright: /tmp/run/cfs-pw.sh <file> (start vite on 5441 first).
- Four planted backend bugs all noticed (/tmp/run/cfs-plant.sh). None planted in the viewer.
- In list-state.test.ts three tests failed once while the dev server reloaded the page (the commit hook rewrote files in one run; the other reload has no known cause). All passed when run again.
- public.yaml also gained discardPendingMerge, which a lower branch had not regenerated.

## Next
1. Look at CI. 2. A second reader, mainly for the migration and FwData reading (CustomFieldTexts). 3. In #149: recreate the migration last, copy its SQL, change the migration id in SearchIndexUpgradeTests; make #192 count custom texts as searched text; add the maps to any other EntryFilterMapProvider.
4. Decisions to confirm: one meaning is enough for "Is empty"; no choice of writing system.
