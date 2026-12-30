# Subsenses, read-only (branch claude/subsenses-read-only, worktree /home/user/wt/subsenses)
Checked 20:25 UTC Dec 29: no other branch or PR on the fork builds this (only the experiment, claude/lab-hierarchy-senses, #246).

## Design
**Mirror, not tree sync.** FieldWorks owns the tree. FW Lite stores a copy of it and never writes it back.
- **Stored for good:** one nullable property `Sense.ParentSenseId` (column on Sense, no foreign key, not in GetReferences) and ONE change type `SetSenseParentChange {EntityId, ParentSenseId}`. Written only by the last step of the FieldWorks sync.
- **Rejected:** SetParentChange<T> for any type + SubmitMoveSenseInTree/SubmitCreateSenseInTree (#246): lets FW Lite move senses, and needs loop checks, rule 5, rule 10 and order tidying in a permanent format. JsonPatchChange<Sense> (zero new types): older apps know that type and throw on the unknown property (stops the sync on some versions); the unknown new type is kept as OpaqueChange instead. Also would open the parent to every caller that can patch a sense.
- **Sync step:** after both directions are done, read FieldWorks' tree (sense id -> parent id) as it is now, compare with what the CRDT stores, write the differences. Compares absolute states, not the snapshot, so it fills existing projects, repairs itself after a crash, and does nothing in a second sync. The entry comparison (EntrySync/SenseSync) does not look at the parent at all.
- **Reading:** a parent counts only if it stands above the sense in the entry's list with nothing foreign between (walk the list with a stack of ancestors). Otherwise the sense is shown at the top level. So a stale, deleted, foreign or looping parent can't hide a sense, change the order or hang. One function in C# (`SenseNumbers`) and one in TypeScript with the same test cases.
- **Base:** #189's branch (claude/subsenses-stay-on-move), which holds #118 and #138, on develop. The mirror doesn't call their code, but the screens now invite people to move and delete in a visible tree, and without them a delete drops subsenses, some moves hang the sync, and a move to another word takes them along. No links/merge/reversal branch needed: nothing here reads or writes their types.
- **Model version:** next free one on this base (3), behind a constant. On the combined branch it takes the next free number (release 3), and the EF migration must be recreated there.

## Interactions
- **Move in FW Lite:** still a flat order. After the move, numbers follow the list; the sync puts the sense where #138/#189 decide and then the parent is copied back. After moving a parent past others, its subsenses show at the top level until they follow (2 syncs, #138's known limit).
- **Delete parent:** subsenses stay, shown at the top level; #118 moves them up in FieldWorks; the sync then stores the new parent.
- **Restore a word or sense:** the stored parent is kept while deleted, so nesting shows again. If FieldWorks already deleted it, it is created flat there and the next sync clears the parent. This is a loss of nesting that exists today.
- **Merge (#288):** subsenses of the merged sense keep a parent that is gone -> top level until the sync has merged in FieldWorks; then the real parent is copied. So "rule 10" is not needed: nothing derives FieldWorks' tree from the stored parent.
- **"First sync undoes unsynced moves":** can't happen, the parent is not part of the comparison.
- **Older app:** keeps the change as unknown, shows today's flat list, can move and delete as today. After its update the parents are replayed (needs #244/#257 for data received earlier, as every new type).
- **Older server:** never writes parents; new apps show the flat list. Rolling back the server leaves stale parents; the next new sync corrects them, FieldWorks is never touched.
- **Editing later:** possible with a new change type on top; the stored property stays.

## Risks and answers (written before coding)
| # | Risk | Answer |
|---|---|---|
| 1 | Sync writes the parent into FieldWorks or changes its tree | Test: existing project + parent fill -> 0 FwData changes, same tree |
| 2 | First sync undoes a move, reorder, delete not synced yet | Tests with an unsynced move to another entry, reorder, delete |
| 3 | Second sync isn't quiet | Test after every scenario; #189's random tests with parents compared |
| 4 | FW Lite writes a parent by patch, create or update | Tests: patch refused; create/update entry and sense ignore it |
| 5 | Loop or dangling parent hangs or hides senses | Unit tests on numbering in both languages |
| 6 | Concurrent delete/move of the parent on another device | CRDT test: sense stays, replay gives the same |
| 7 | Older data/snapshots/projects | Verified files: only additions; null is not written to JSON; migration test |
| 8 | Older app gets the change | Written reason + existing unknown-type tests; JSON shape pinned by the regression data |
| 9 | Not counted -> server doesn't push | The count is in CrdtChanges; tested |
| 10 | Import of a new project has no parents | Both import paths tested |
| 11 | Dry run writes for real | It writes to the temp copy; tested |
| 12 | Parent change after a FieldWorks promote/demote | Test: nest, unnest, move below another |
| 13 | Diff/history screens and activity break on the new type or string numbers | Vitest + C# activity test |
| 14 | Speed on big projects | One id query per sync, one change per nested sense (measured in #246: about 2 KB each) |
| 15 | Phone width: deep trees squeeze fields | Indent only from desktop width; numbers carry it on phones |

## State, 20:54 UTC
Built, pushed at 32bdad242, draft PR 308 on claude/subsenses-stay-on-move. Fork FwLite started by hand; not waited for.
- First commit changes InsertSense: a subsense moved below the last one of its own parent stays in it. Two expectations in #138's MoveSubsenseTests changed for this. Drop that commit to go back; then change the "reorder" case in SenseParentSyncTests to "p(b),a,q".
- All 15 risks have a test or a reason; not run: 8 with a real old app, 14 on a big project.
- Local run: new and #138/#189 sync tests, sena-3 live sync, CRDT/validator/format tests, viewer unit tests, 14 Playwright tests, real FwLiteWeb with sena-3 (import and direct).
- A Playwright config with this machine's Chromium: frontend/viewer/tests/ui/local.playwright.config.ts (excluded from git), run /tmp/run/ss-pw.sh <file>; vite on port 5437 must be started first (5391 belongs to another worktree). Without it Playwright silently uses another server.

## Next steps
1. Look at the Fork FwLite run; fix what is red.
2. Independent risk agent (permanent format + sync step), then Devin.
3. Combined branch: next free model version, recreate the migration there (and patch its id in sena-3-live.verified.sqlite), exempt ParentSenseId in #299's test, change the number type (string) where #283/#284/#288 count senses, use senseNumbers in their new screens; run one test that merges a sense with subsenses.
4. Goes into release 3; FwHeadless first.
5. Maybe later: moving a meaning on screen takes its subsenses along (only orders, no new type).
