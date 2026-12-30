# Independent review of the speed fixes (Harmony 21, lexbox 362 and 363)

## Risk list, written before reading tests and notes/speed.md
Lookup by type
1. The list of types leaves out a type that holds a link, or a copy, or a third kind of link is added later.
2. A stored type name differs from today's class name (old snapshots), or a subclass that OfType matched and a name doesn't.
3. The type condition picks an older snapshot of an entity instead of the newest (deleted, no longer referring).
4. The four paths differ: database only, own index after 30 lookups, everything preloaded, replayed but not yet stored.
5. Order of results differs, so emitted changes differ.
6. New interface member breaks apps that implement IChangeContext, or the plain call changes.
List of words to review
7. An edit type that touches a second word, or whose word is only known from history (moved, deleted, merged).
8. The commit number: used again, renumbered, read before or after a commit from another window.
9. The kept list of one project used for another; a sync with more edits than the limit; edit and other change in one commit.
10. Marks: taken away, arriving before the word or the edit, replaced by an older one, on a word that was deleted.
11. Combined app: merges, subsenses, variants, custom fields have rules this branch doesn't know.

## Lookup by type: answers
- **Can it miss something?** Not as it stands. Every caller that names one type filtered by exactly that type before. Only `EntryLinks.LinkTypes` is a real list (components, variants), and those are the only types that copy a headword or the entry of a moved sense. No object type derives from another, and a type's stored name is its class name.
- **What if somebody forgets?** Nothing failed before. Now `LookupTypesTests` fails for any new object type or reference that nobody sorted, for a link that isn't in the list, and for a derived type or a repeated name.
- **Old lookup as the control:** `LookupControl` is a reaction in tests only. After every change to an entry, sense or link, in every replay, it asks both ways and compares ids, order and deletion times, the named lookup first. It runs in one history of copies (seed 4) and four of merges (seed 31) in lexbox, and five in Harmony (`NamingTypesFindsWhatGoingThroughEverySnapshotDoes`), each with late commits, several devices and a full replay at the end.
- **Other apps:** the new member of `IChangeContext` had no default, so an app with its own context (a test double) didn't compile. It has one now. The plain call sends the same SQL as before.
- **The two copies:** the same for what #21 changes. `FastProjection.cs` and `ProjectionOrderTests.cs` differ from #21's branch because lexbox also has Harmony `claude/swap-unique-values`.

## List of words to review: answers
- **Fault, fixed:** a patch that restores a sense (`Undelete.Sense` in the combined app, or any newer app) also writes its word. It counted as an edit of that word only. If the sense came back in another word, the first word stayed in the list and in the number, while its own sign said "reviewed". Patches of DeletedAt, EntryId and SenseId now lead to a full count.
- Everything else that touches a second word isn't in `EditsOfOneWord`, so it leads to a full count. An edit of something that is gone does too.
- Part of speech: setting one is an edit of that word. Renaming or deleting one leads to a full count.
- A second window shares the kept list of the same project. The last commit is read first, so a commit that comes meanwhile is looked at the next time. By reading only.
- Switching projects: the key has the device's id and the file. By reading only, unchanged by #363.
- #363 has all of #304 (c3a862e4d). The clash is between that commit and the combined app, in HistoryService.cs and change-summary.ts, and is solved on the lab branch: the mark is taken away by `Removed`, no longer by a missing `Seen`.

## Planted bugs
| Where | Bug | Caught by |
|---|---|---|
| Harmony | newest matching instead of newest snapshot | both |
| Harmony | other types come along from the index | both |
| Harmony | other types come along from the replay | both |
| Harmony | deleted ones of the baseline left out | control only |
| Harmony | order by id dropped | control only |
| Harmony | only the first type asked for | both |
| lexbox | variants not in the list | control, types test |
| lexbox | a comment thread refers to its subject | control, types test |
| lexbox | homographs looked for among senses | control |
| list | moves count as an edit | random history (new seeds) |
| list | gone objects ignored | existing test |
| list | restored senses count as an edit | new test |
| list | commit numbers not checked | new test |
| list | more edits than the limit cut off | new test (its first version missed it, changed) |
| list | edited words not taken out | several |
| list | a deleted sense counts as an edit | nothing, and rightly: it is gone, so it is a full count anyway |

## Branches
- **For lane 1: claude/lab-speed-fixes-on-batch25, head c90f18131.** On claude/lab-batch25-lane2 at d40a82c42: #362 at c37d13dd2, #363 with #304 up to eda7bb095. It adds no clash with claude/everything (5f0d5495a) to those that lane 2's batch has already.
- **Don't merge claude/lab-speed-fixes-on-everything (aec777723).** It took #362 after that had got the newest #298, and with it `MergeSync.PlaceSubsensesOfMerged`, which is for a flat list of meanings. claude/everything left that out on purpose, because #308 has a sense tree. It also doesn't compile (a method twice). I didn't rewrite or delete it.
- Another session merged newer lower branches into #362 (dacfe4292) and #363 (26567730e, the screens of #309) while I worked. Both are kept. #363's base is still claude/reviewed-mark, so it shows #309's changes too, until its base is claude/reviewed-mark-screens.
- In the combined app only: `TheListAgreesWithTheWords_AfterMergesToo` (merges, undo, variants, restored words; seeds 21 to 24), and custom fields in `LookupTypesTests`. A new kind of reference there fails that test on purpose: sort it into a link or not.

## Not tested
The app itself, phones, two real windows at once, the timing after the fix (one more look at the paths of a patch for each new edit).

## Runs
- Harmony ff13055, whole suite without the timing tests: 764 passed, 3 skipped (known), format clean.
- #362 at 3d1f71b4b, changes, merging, homographs, config, model: 783 passed, 1 skipped. Not run here since the newest #298 came in (d22096a5c).
- #363 at d8c41da80, reviews: 65 passed. Not run here since #304's last test and #309's screens came in (26567730e).
- Lab c90f18131: 1,240 passed, 1 skipped, and 42 of the sync with FieldWorks (rare merges, random merges).
- CI, all started by hand: #362 52734379519, #363 52734324130, lab 52735277650. None had finished at 11:10 UTC.
- Worktrees: /home/user/wt/sr-harmony, sr-links, sr-list, sr-lab.
