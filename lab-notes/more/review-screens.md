# Independent review of the 8 screen commits (started 21:03 UTC)
## Own risk list, written before tests/notes/PR text
177: R1 link text "–" for a missing/unnamed main word; R2 link resolved relative to the wrong base; R3 row preview wrong for whitespace meaning or non-variant; R4 line stale after removing the link; R5 long/RTL headword in button; R6 empty headword in button; R7 duplicate mains (link to entry + sense)
144: R1 restoring twice / over newer work when the word was already restored elsewhere (activity, sync, bar); R2 notice outlives its project, also when closing during the deletion; R3 failed restore loses the notice; R4 word changed between prompt and deletion (id/name); R5 many permanent notices; R6 `known` fetched but stale; R7 onSync result for another word; R8 restore of an FwData word while its bar is open; R9 empty headword
156: R1 "Synced"/green while work is unsent (stale count, count failing, edit during the sync); R2 numeric enum 0 for Success; R3 "Finished" after failure / thrown error; R4 state left after project switch; R5 waiting forever for remote; R6 grey for no server; R7 NoServer never published; R8 unhandled rejection
162: R1 second count on 25k words; R2 nothingAtAll from an old query; R3 focus lost after removing the last filter; R4 chips disagree with hasUserFilters; R5 removing one filter removes another; R6 place wrong with extra results, or while loading; R7 msg labels lose translation; R8 phone width
## Results (21:45 UTC)
Undone fixes: all four fail their tests. Planted bugs: 1 of 6 caught at first (B3 notice not closed). Missed, now tested: types of the first link only (177), restore over a word that is back (144), sync that threw = "Finished" (156), place ignores results from definitions (162), no name for the part of speech filter (162).
Fixed: 156 c10003326 dot stayed "Synced" while an edit waited on a slow server (recount within 5 s of an edit); 144 addc9b4c7 orphan notice after a second deletion; 162 aa4fb5649 focus lost after the last filter; 177 3f3a2df6e test only.
Real backend: example project on all, FieldWorks project (30 words) on 144, 162, 177, CRDT project with 25,000 words on 162: second count 25-30 ms, 270 ms cold. All behaved.
CI: 162 red = entries-list "adding entry at end…" in WebKit = the known :441 test, now line 567. 177 red = FwDataFactoryCloseTests, a file race in the shared writing system folder; no .NET change on the branch.
## Small findings, not fixed
- 144: project closed while a deletion runs: its notice appears afterwards, Restore then fails with an error. Many deletions stack up notices that never expire and cover the bottom of a phone.
- 144: the notice stays when another device restored the word; Restore then does nothing and says "was restored".
- 177: a word whose first meaning is empty but second isn't is shown as "Variant of".
- 162: "Filters are on" shows for a moment before the second count. The place is read out whenever a word is opened.
- 156: a sync that throws before it starts publishes no status, so an old "Success" stays (existed before).
- 144: with more than three notices the older ones hide behind the newer, 'was restored' messages included, until those are closed or gone (tried on a phone size, real FieldWorks project).
Devin: 156 clean at c10003326. 162 at aa4fb5649: 1 small finding outside these commits (New word pressed in the moment after a reload misses the saved filters' values), noted. 144 at addc9b4c7: linked words deleted together couldn't be restored in FieldWorks: reproduced in the real app, fixed (next commit). Components restored from the notice go to the end of their compound: true, same in the bar before, noted. Status is published before the sync date on this branch: true, #156 changes the order, noted.
## End (22:07 UTC)
Heads: 177 3f3a2df6e, 144 6c1940fe8, 156 c10003326, 162 aa4fb5649. Fork FwLite green on 177 (52011868718), 156 (52010356384), 162 (52011805203). 144 (52013316225): only the known WebKit test entries-list.test.ts:441 failed; failed job started again.
Devin at the final heads: 177, 144, 156 clean; 162 one small, older finding, noted.
Branches stacked on these four have not been merged up.
