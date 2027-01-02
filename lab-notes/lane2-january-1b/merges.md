# Real merges from the history (January 1, 2027)

Branch `claude/lab-chains`. How to run: "Real merges" in `backend/FwLite/SyncChecks/README.md`. A run adds its results to `merges.txt` in the cache (`/tmp/SyncChecks/cache`).

## 1. How many there are

Only elawa-dev-flex has a history with forks. `Replay/merges.tsv` has the list.

| | |
|---|---|
| Forks / merges by Chorus | 71 / 72 |
| Both sides changed something that FwLite syncs | 49 |
| Both changed the same entry (or list item) | 14 |
| Both changed the same value to something else | 7. Mostly forms of words |

## 2. How it is judged

`RawMerge` joins the files of both sides itself: both stay, FieldWorks wins the same value, a delete wins over an edit, lists and lists of writing systems are joined. It reads only the files and asks no product code. FLEx must have exactly that after the sync (`RawComparison`), both sides must be equal, and a second sync must write nothing. What gives way is counted and printed by kind. What Chorus made is printed too, but doesn't fail.

For shared-out work (`SplitWork`), `RawMerge` must come to the real later commit too, which checks the judge itself.

## 3. Results

- **Real merges:** 32 of the 49, both ways round, 64 runs, all clean. All 14 in which both sides changed the same entry are in it, both ways round. The last result of each case counts: three first failed through a fault or a missing reason in the test, and passed when run again. The rest of the 49 haven't been run.
- **Shared-out work:** seeds 1 to 23. 18 are clean. Seeds 12, 19 and 21 have open findings, see below. Seeds 2 and 3 only had new texts in word analyses after a meaning had moved. That has a reason now, but the two weren't run again.
- No edit of either side was missing without a conflict.
- **CI:** one real merge (45 s) and one seed (92 s), both measured beside other long runs. Under two minutes on a quiet machine is likely, but not measured.

**Unlike Chorus**, always the same three, and no fault of ours:
- Spaces at the start or end of a text that one side typed: FwLite keeps them, the merge commit doesn't have them.
- Homograph numbers: in the two entries that were looked at, the merge commit has numbers that neither side had. Probably FLEx numbered again after the merge. FwLite keeps those of the side that changed them.
- 47542ec72d84: both sides changed the list of writing systems. The merge commit has only one side's, and lost two writing systems. FwLite's sync keeps both. There, two entries of the merge commit are in neither side.

## 4. Open findings

1. **The name of a variant without any form** (seeds 12 and 19, entry ac3187a6). FieldWorks' side calls it "(Unknown)" in the link, and FwLite reads an empty name, although its table `Variants` has "(Unknown)". The two read it in different ways: `LexEntryHeadwordOrUnknown`, and `QueryLinkName` as an expression in `LcmCrdtKernel`. Steps: a variant link whose variant entry has no lexeme or citation form, then a sync. Why only these seeds show it isn't known. Nothing is lost. To be judged: probably a small fault of ours.
2. **Seed 12, homograph number of 3abdabaa.** FLEx's own commit has 0 and 2 for two homographs, and the sync makes 1 and 2. That is right, but `HomographNumbers.IsCorrected` doesn't see it. Probably a fault of the test, and maybe the same as the two pairs marked NOT JUDGED in `chain-back.tsv`.
3. **Seed 21, `special/external-resources` of `en.ldml`** has neither side's value after the sync. Not looked into. It may be the font that `chain-back.tsv` has as NOT JUDGED.

To see one: `SYNC_CHECKS_MERGE_SPLITS=12-12 SYNC_CHECKS_KEEP_WORKSPACES=1`.

## 5. Exceptions, all proposed

They are in `MergeKnownDifferences`, each with a condition on the object. The reasons are those of `ReplayKnownFailures` or `chain-back.tsv`:
wrong homograph numbers that FLEx left; empty lists of pronunciations, empty custom texts and empty examples; the abbreviation, and the place in the list, of a new part of speech; the type of a new translation; emptied complex form references; variant references without a main entry; the form that liblcm keeps or adds for texts whose word is deleted or moved; fonts and spelling dictionary of new audio; and hidden writing systems that come back (#3204), also in the comparison of both sides.

Two of them have no condition beyond the kind of finding: the emptied complex form reference, and the values that are only empty instead of missing.

## 6. Planted bugs

| Bug (`Exam/`) | Noticed |
|---|---|
| `merge-current-state.patch`: the sync compares FieldWorks with FwLite's present state, not with the synced one | The real merge and the shared-out work: everything new of FwLite's is missing |
| `merge-whole-text.patch`: a changed text is written in all its writing systems | Shared-out work by value: 248 forms. In the real merge only through the second sync. |
| `devices-stale-rows.patch`: after a late commit, the tables of the app keep rows that it took back | 4 of 20 seeds of `ManyDevices`, before none in 340. |

They were run by exchanging one dll, not with `run-exam.sh`.

**The stale rows** in three steps: `a` adds an example to a meaning and deletes the word. `b` had moved that meaning to another word before the delete, and that commit arrives late. The meaning is back, and with it the example, which no commit after the move names. Without `staleRows` its row stays gone from the app's table and the search index. Earlier plans hid it, because the oldest commits came last, and a replay from before the example makes its row again. So this meeting now comes last in a plan (`LastMeeting`).

## 7. The synced state

`SyncStep` now saves it as FwHeadless does: written before the FLEx project is saved (`beforeSave`), with the record of lexeme forms and FieldWorks' own values for unresolved media. The import records the lexeme forms too. The saved lexeme forms are compared with FLEx's. Only `EditBetweenTheSyncAndSavingItsState` still saves it the old way, because it is about that; on the server the merge in a copy prevents that fault.
**The rest of SyncChecks hasn't been run with this.** CI has to show whether anything else changes.

## Open

- Seeds 12, 19 and 21, the real merges that haven't run, and seeds 2 and 3 again
- The last change (joining lists of writing systems) and the reason for new audio have run only in a few cases
- More seeds, especially by value, with runs of commits that change writing systems
- FwLite's side is what the sync makes of a FLEx user's work, so edits that only FwLite's screens make aren't in here
