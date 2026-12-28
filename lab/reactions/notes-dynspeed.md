# dynspeed: settled the open points of the dynamic changes foundation

Heads: Harmony fork PR 17 1e8026e, lexbox fork PR 281 959b9772e (backend/harmony identical, script /tmp/run/ds-synch.sh). Worktrees /home/user/wt/dynspeed-harmony, dynspeed-lexbox; dynspeed-hmain is upstream main, for comparing.

1. Speed. Profile (dotnet-trace): 90% of a rename was the search table (FTS5, no index on Id), one full read per changed word. dfb5f4b39: skip words whose searched text is the same, and one delete plus one bulk insert for the rest. 27 -> 3 s, 46 -> 3-6 s, late commit 62-65 -> 5 s, delete a domain 46 -> 2 s, import 99 -> 39 s; first sync 38 and rebuild 25 s unchanged. It would help develop's imports without reactions too.
   6792d8b kept: without it 5.4 instead of 3.0 s.
   Not done: InsertSnapshotRowsAsync instead of AddRange in FastProjection.AddSnapshotsRawAsync, 20-50% more; Commit.Snapshots stays empty then, a Harmony test relies on it.
   Harness: /tmp/DynspeedHarness.cs (needs Seed() in BulkCreateEntriesTest), scratchpad ds/run.sh, prof.sh, an.py.
2. Harmony: 25354b0 delete circles (5,000 random graphs equal main), 3f572c7 parent of another type (sample + README), 1e8026e Devin on 25354b0.
   LexBox: 5 changes still ask IsObjectDeleted(parent). Harmless, no id is ever shared by two types. Whoever derives ids must use GetCurrent<T>.
3. Duplicate link: 8089722b0, FollowedSense (bool) is now FollowedSenseFrom (Guid?), snapshots only. Left: second link made for the new word by a device without the first link; delete twice.
4. Restore: cddcfa6ce, entries and senses refresh their copies when revived. Links don't. New kinds of holders (variants, etc.) need the same, rule in backend/FwLite/AGENTS.md.
5. Skip default and total cap: described in PR 17, not built.
6. Devin clean on both final heads.

Lesson: an FTS5 row id test passes for nothing when the last row is rewritten; plant the bug before trusting a new test.
Not tested: a phone, sena-3 locally (CI only), the app itself, #143's own code merged with this branch.
