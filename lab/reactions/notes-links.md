# Notes: links (links and variants on reactions)

Start: 2026-12-28 12:20 UTC, from ebbb0ac5c (claude/dynamic-changes). Worktrees: /home/user/wt/links-lexbox (work), /home/user/wt/links-old (#168 at 685a54646, read only).

## What could break (written before any code)
Links to a meaning that moves
1. A link made offline, dated BEFORE FieldWorks merges the old word away: must follow the move, then not go with the word.
2. The same, dated AFTER the merge: the word named in the change is deleted already; the change must look at the meaning's word.
3. Link authored by an app before version 4 in case 2: dead today. If the new rule covers it, old dead links come alive and go to FieldWorks.
4. Loops: FieldWorks holds loops through a meaning. A move that closes one must not delete the link (dynamic-changes does that now), or the next sync deletes it in FieldWorks.
5. A meaning moves into the word that links it: link hidden, not lost; comes back when it moves out; also when the old word is deleted meanwhile.
6. Old histories: old FwHeadless wrote "add new link, delete old one" after a move; replay must keep exactly one. Old loop rule replayed over links that now sit elsewhere can refuse a link that was live.
7. A deleted link stays deleted: deleted by id on a device that didn't know the move; deleted on one side while the meaning moved on the other.
8. Two devices, any arrival order, rebuild, tables = snapshots; rows of links must have both foreign keys.
9. Headword copies on variants stale after a rename.
Variants
10. Types as a set: concurrent add/remove of types survives a move of the meaning (link keeps its id).
11. Duplicate links: same variant and same meaning through two different words = one link.
12. Standard types on first use only; reading stores nothing.
13. Reaction loops: refresh of a link must not set off another refresh.
14. FieldWorks sync: move in FW only, in Lite only, both, to different words; link removed on the other side; second sync changes nothing; dry run the same.
15. Stored formats: MainEntryId in snapshots and changes must be filled; snapshot column and migration; sena-3 files.
16. An app at version 3 that gets variants (opaque), then updates.
17. One model version 4 for everything: changes listed with invalidateFrom 0 where the replay of old ones changes, else not.
18. Restore (#143): reactions skip deleted links, so a restore must refresh the word.

## Design that was built
- **One rule:** a link to a meaning is always under the word the meaning is in. A reaction on Sense moves components and variants in place (`link-entry-of-moved-sense`), a reaction on Entry keeps their headwords (`link-headwords`). Every move counts, also by old apps. A move never deletes a link (loops and "into the linking word itself" stay, as in FieldWorks).
- **Adding a link** looks at the meaning's word, so a link dated after a FieldWorks merge survives too. Links by apps before version 4 keep their old rule: they die with the word they name, so no dead old link comes alive through that.
- `ComplexFormComponent.FollowedSenseFrom` (snapshot JSON only; the dynamic agent arrived at the same field): the word the link was added with. Used for (a) old FwHeadless' "add new, delete old", (b) the old loop rule, which must see links where old apps saw them. Without (b) a replay loses links: test ALinkThatWouldOnlyCloseALoopWithALinkThatFollowed_IsKept.
- Variants need no such field: no released app ever wrote one.
- Variant to a meaning of its own word: hidden in Lite (MiniLcmRepository.Variants), as FieldWorks does; a component is shown by both.
- Sync diff (#168's EntrySync): puts links of both sides on their meaning's word before comparing. #281's own version of that and its "remove links first, before entries" are gone: not needed once a move can't delete.
- Links are found by meaning (FindComplexFormComponent, FindVariant).
- Harmony PR 8 (swapping unique values) isn't needed for links and variants any more: no unique index on variants, and links to meanings can't swap keys. Merging may need it.

## When an offline link is still lost
Only when what it points at is gone: the meaning itself was merged into another or deleted; a link to the whole word that was merged away; the linking word deleted. And a link written by an app before version 4 that is dated after the merge. Table: VariantToSenseTests.ALinkMadeOfflineDuringAMerge_IsLostOnlyWithWhatItLinks.

## Found on the way
- History dialog of any object that changed only along with another (a link whose meaning moved, a sense whose domain was renamed) threw. Fixed in links-dynamic: such rows are left out.
- Received move of a meaning didn't refresh its complex forms on screen. Fixed.

## Branches
- claude/links-dynamic (on claude/dynamic-changes 959b9772e, contains #154): 793f0a736 amended -> see git log. claude/variants-dynamic (on that, contains #168). claude/lab-links-on-reactions = variants + sync-checks-5, only for CI. No pull requests opened. #154, #168, #177, #224, #255, #256 untouched.
- `git merge-tree` of variants-dynamic with #177: no conflicts (not built together).

## Evidence
- Six planted bugs (/tmp/run/links-mut.txt): every one noticed.
- Old histories against a small model of today's app: 420 histories of 60 changes, 1 loses one link (328; needs a double link in an old app, a move back and a loop). Written down in OldLinkHistoryTests.
- #281's random histories with variants added: seeds 10-24 x 140 steps, six devices, rebuild, tables: green.
- Local: #154/#168 suites: LcmCrdt 344 (last merged state before 959b9772e), FwLiteProjectSync 363 with VariantSyncTests unchanged, sena-3 17.
- sena-3 files made again: entries identical to before apart from variants; same 11 types and 3 links as #168.

## Tests changed because the result changes
- ModelVersionUpgradeTests: ALinkFromAnOldApp_KeepsItsEntry -> _FollowsItsSense; ANewLinkThatAnOldAppReplaces_IsLostWhen... -> _IsKeptOnce (never lost now); NewLinksThatAnOldAppReceived and the variants upgrade test: every upgrade is a full rebuild, no Move change.
- MovedSenseLinksTests: the two "left behind" tests lose the repair step; ASenseThatMovesIntoTheLinkedEntry: component goes along and comes out again; AComponentThatAnOldAppReplaces: two orders left, both keep it.
- CopiedDataTests (#281): a sense that moves into its complex form no longer deletes the link. CopiedDataRandomHistoryTests: allows that.
- VariantToSenseTests, HistoryServiceChangeContextTests: AddVariantChange gets the word instead of null. UseChangesTests without the Move change. ListItemCopiesTests covers variant types.
- #281's test of a link that must be removed before the move still passes, without its special step.

## Open
- Nobody but the author has read this; no Devin.
- Moving a meaning with 500 links: about 0.4 s, without links 0.02 s (one run, busy machine).
- Not run: sync kills, real Send/Receive, old builds, the app itself.

## Sync checks (replays, footprint, upgrades, simulator), same harness on both ways, CI runs 52306013276 (#168) and 52306044381 (new)
- Harness = sync-checks-5 plus #149's knowledge of variants, on claude/lab-links-on-reactions only. Both are red, because the lists of known failures are develop's.
- Unexpected findings compared as a whole (/tmp/run/newA, newB, scdiff.py): the same for links, variants, replays and the simulator (138 passed, the same 5 red). Only two kinds differ, both from below these branches: descriptions leave senses on opening (#217, meant), and more "no such column" log lines when a very old project opens (9 instead of 5; read off the code, not traced: #267 opens the database once more to look for a leftover migration lock).

## Final heads, CI
links-dynamic b4eb77900 and variants-dynamic c462c1a48: all three jobs green (.NET with sena-3 and the EF/TypeScript checks, viewer unit, viewer UI).
