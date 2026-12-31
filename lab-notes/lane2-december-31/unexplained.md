# unexplained, start 02:13. Worktree /root/wt/unexplained, claude/lab-unexplained from 64b73f4ad

## 4 ChangeSerializationTests: PROVEN, not a race

AutoBogus 4.0.991 caches its generator of a type by Type.GetHashCode(), a random 26-bit number per run (GeneratorService, CachedType.CacheKey, decompiled). Two types with an equal number = the second gets the first's generator, for the whole run, so all three theories of the class failed on the same pair (CreateRemoteResourcePendingUploadChange / RichSpan). Reproduced with the same exception by looking for two types with one hash code. Fixed upstream in 11.0.1048. Branch claude/faker-mixes-up-types from develop: test (fails first) + package 11.0.1074.
(correction: 11.0.1074 still keys its cache of members by the hash code and fails the same test, so no new package. Fix: a new faker per generated object; 12,561 pairs of types that could collide become 2,521, so about five times rarer: ~1 in 5,300 runs -> ~1 in 27,000.)

## 3 search-more-fields: cause shown

virtua keeps a new or shifted row visibility:hidden until measured (270 ms with CPU 6x slower). Playwright's press() = focus() + key; focus() on a hidden button does nothing, so Enter goes to the search field, where it opens nothing. Shown by focusing it the moment it exists: active element stays INPUT. scratch tests in frontend/viewer/tests/ui/scratch (not committed).
Test fix e826c904c on claude/keyboard-word-list (#352), 12 of 12. Not something a user meets: a hidden button can't be reached, and a focused one keeps the focus (no blur in 8 arriving words at 12x slower).

## 1 Subsense x move: PROVEN and fixed

Cause: the first diff (last sync -> FieldWorks) compares flat lists. a,b,c -> a(c),b reads as "b moved behind c" as well as "c moved before b"; it took b (or a), and wrote a move of a meaning nobody touched over Lite's own move. Smallest: a,b,c, FW makes c the first subsense of a, Lite moves a last => a(c),b, Lite's move gone for good on both sides.
Fix (EntrySync.MovedInTheTree + DiffCollection): the sense whose parent changed (and its subsenses) is the one that moved. No new format.
Table TreeMeetsMoveTableTests, 1649 pairs x 3 timings (together / Lite's offline edit older / newer than the sync): faults before 60/53/56, after 13/15/14, of which none loses a tree change or a move of another meaning.
Chorus control (same pairs, two FLEx users, both send orders, 1599-ish pairs): make subsense x reorder: nothing lost. Same as we have now. Chorus doubles a meaning edited by the other side and brings back deleted ones; we don't.
Left: exact place among new siblings when the flat list didn't change (a(b),c: FW puts c last under a, Lite had moved c before a => a(c,b)). To know it the sync would have to write a position for each new subsense, also in projects without stored parents.

## 2 Reversal links: judged, no fix

Tried with the real sync: link removed + meaning deleted in FW, sync, reversal entry merged into another, sync: nothing shows on either side. Only when somebody then restores the meaning in Lite: the removed link is there again, the merged entry's link isn't. The file holds nothing that tells the cases apart (a deleted meaning's link is gone from both), so no simple rule. Cost: one link to remove or set again; no text.
Commits: #308 1d306e67c (fix, table, docs), #405 new, develop, b33d0b869 (generator), #352 e826c904c (test). All merged into claude/lab-unexplained. #308's table leaves out what #370 fixes; the lab has it whole.
Final judge (reorder x move in one list is left to OrderHistoriesSyncTests): before 24/14/11 of 1,566 lost something, after on the lab 0/0/0 (see lab.log), on #308 10/0/0 (the 10 are #370's).
Chorus control, about 1,600 pairs, both send orders: 346/348 differ from what our sync promises: a meaning moved in the tree by one and edited by the other is there twice (25+23+14), a meaning deleted by one and edited/moved/given a subsense by the other stays. Make subsense x move of another meaning: 0. So the fix brings us level there; the rest of the table we do better.
Scripts: /tmp/run/unex/scratch (Chorus control test, Playwright probes), sumc.py.
Lab head f9eaeae74: 211 sync tests pass (tables, orders, random trees, merged subsenses, late moves, marks). CI: Fork FwLite 52891348029 (lab), 52891384197 (#308), 52887971591 (#405).
