# Chains: long lines of real commits (January 1, 2027)

Branch `claude/lab-chains`, from `claude/lab-batch39`. How to run: “Chains” in `backend/FwLite/SyncChecks/README.md`. Python 3.12: put a folder with a link `python3` to `/usr/bin/python3.12` first in `PATH`.

## State

| Part | State |
|---|---|
| 1. Long chain (`ChainRun`) | All 511 syncs are done, in the longest line of commits from parent to child. The other 82 commits are on side branches and aren't in it. |
| 4. Many devices (`Simulator/ManyDevices`) | Works. About 260 plans on the clean code, no device differed. |
| 3. Turned round (`ChainDetours.TurnRound`) | Done once from step 20 in portions of 20 |
| 2. Skipping (`ChainDetours.Skip`) | 4 random skips, only between kept states (every 20 steps) |

The cache has the kept states in `chain-elawa-dev-flex/at-NNNN`, and `steps.txt`, `back-*.txt`, `skips.txt`. It is in `/tmp`, so a new machine has to make it again (1.5 hours).

Measured: a step takes 6 to 12 s, and a full check 25 to 65 s. So a full check comes every 20 steps and when the sides differ in a new way. The short chain took 10 minutes beside another test run, which is more than the few minutes wanted.
A plan for devices takes 10 to 12 s and three run at once: about 900 an hour on the busy machine, **not the thousands wanted**. Most of it is the devices' own steps. A Release build and a RAM disk didn't help.

## Findings

1. **Nothing new builds up on the way from FLEx.** Every one of the 27 or so full checks: a second sync wrote nothing, and replay and new download had the same tables. The only differences are writing systems that FLEx hid or removed (#3204, first at 46be07a2d2c1, 09b0f242c1e5, 776ceaa96f20, 659ac6c510be, cf1566a28cb7). New is only what that means over time: sync adds them to FLEx again in every later step.
2. **Empty complex form references pile up in FLEx.** Steps: an entry gets a complex form type (FwLite adds the reference in FLEx), a later sync brings its removal. Then the reference stays without type and components. First at step 123, cdaa868cb260; 20 entries at the end, and all 20 have exactly these two changes. FLEx: no reference. After sync: an empty one. Same cause as the known “deleted, but only emptied”, which Replay sees only for references that FLEx made. Verdict: a small fault of ours or liblcm's, to be judged. It loses nothing.
3. **Homograph numbers on the way back** differ for 2 to 4 entries in some portions, first in steps 21-40 (35501684ca9d). Not traced. Probably numbers that FLEx itself left wrong.
4. **linq2db logs “Mapper has switched to slow mode”** in about 1 of 40 plans, because a query gives text in one row and bytes in another. Shortest: chain step 260, seed 101: `c edits variant e8849e77 a9b158cf; c edits variant 18909083 6e9a5601; c edits move f21ffa46 fe5f808f`. Stored columns have one type each, so it comes from a query. Which one isn't known. Data is right, only slower.
5. Skipping 160 to 360 gives two writing systems less or more than going step by step: #3204 again, because FwLite never saw them shown.

A fault of the test, cured: on the way back, recordings didn't reach FLEx and the next sync took them out of FwLite. The workspace didn't know those files. Worth a look in the product: does the same happen when FwHeadless's table of files lacks one?

## Planted bugs

| Bug | Noticed by |
|---|---|
| Definitions aren't synced (`definition-not-synced.patch`) | Short chain, in its first step |
| The search index is updated only if exactly one entry changed | Short chain, in its first step. Devices: first seed, 16 of 20 seeds, shortened to two edits. |
| Commits are ordered without the counter | **Not noticed** in 20 seeds. All devices then have the same wrong order. The simulator's own scenario has to catch it. |

The patch `Exam/simulator-random-search.patch` no longer applies to this branch, so the search bug was made by hand. The new checks have no patches in `Exam` yet.

## Exceptions, all proposed

- `ChainKnownFailures`: the writing systems above, and the names that sync fills in for them
- `ProjectTables`: the order of texts in a search record. The code says that no search looks at it. Older snapshots that only one device keeps aren't compared; the newest of each object is.
- `SearchIndex`: a form, gloss or definition in a writing system that FwLite doesn't have needn't be indexed
- `ChainRun`: corrected homograph numbers are allowed also when a writing system came back in the same sync
- `ManyDevicesTests`: the slow mode of linq2db is counted and doesn't fail
- `TurnRound` starts after step 20, because step 1 is a merge, which the server never takes back to FLEx

## Open

- `TheWholeChain_StaysEqualToFlex` ends red: what it finds isn't in the known failures yet, and its kept steps still have the corrected homograph numbers from before they were allowed.
- `TurnRound` and `Skip` only write a report. They never fail.
- Many more device seeds and skips, smaller portions on the way back, finding 3, and faster plans and short chain
- A planted bug for the devices that depends on the order of arrival, and one for the way back
