# reader41: second look at "new in merged" (A) and the window save message (B)
## Own risk list, before reading window41's notes
A1 sync killed after the first diff, before the record is saved: a text typed late in A, arriving before the next sync, is taken as known: lost
A2 merge undone in FieldWorks or A brought back, later deleted on purpose: everything new in A since goes into B, old texts too
A3 wrong guess: a late meaning goes into the word that the others were moved to. Plain rule: stays deleted
A4 user deletes the whole word A (or meaning a1) in Lite after adding something: it comes back in B
A5 second run after a kill between the writes and the save: text twice, link twice, a link deleted in between back
A6 a write that throws stops every later sync
A7 record never shrinks; snapshot search at every sync with one old merge; 20,000 words
A8 backup/old record: text that somebody took out of B comes again
A9 late new spelling or part of speech lost silently; nobody told
A10 comments, custom texts, subsense of a late meaning
A11 server of release 1: has the table? what after going forward again
B1 message when nothing is lost (retry worked, project closed, read-only), many messages, threads
B2 says what to do
- FOUND F1: server merges in a fork of the database; only commits come back, the record stays in the fork and is deleted: A does nothing on the real server (test WhatComesLateForAWordThatFieldWorksMerged, 7 of 9 fail)
- Record survives now: SyncWorker.CopyMergesOfFieldWorks (also in MergeRoutes). 9/9 with every crash point.
- FOUND F2 restored A, later deleted on purpose: what was new in it went into B. F3 person deletes A/a1 with late part: came back in B. F4 duplicate link deleted before the merge came back. All cured (record dropped when alive or deleted by a person; what is gone before the first diff counts as known). F5 late meaning lost when FieldWorks has A again in that sync: now in A.
- Measured, 20,000 words, 5,000 deleted: nothing remembered 2 ms, 1 merge 11 ms, 50 62 ms, 2,000 2 s and 1.8 MB.
- B: writing systems that can't be saved gave the message though words are in the file (cured); a message per edit piled up (same text replaces the open one now). Checked that an unsaved edit really isn't saved by a later save.
- Branches: lab-read-new-in-merged, lab-read-window-save, lab-batch41 (batch40 fceddef9a + both), claude/reader41-391 (local port for #391; #391 has no fork of the database, no restore, no custom fields).
- batch40's red LcmCrdt test TheHistoryOfEveryWord is cured by fceddef9a (other helper).
- Late new spelling/part of speech: not built; the edit stays in the history of the deleted word. Advice: guide sentence.
- Planted 8 bugs in A: 7 caught, 1 (parts deleted on purpose) needed a test. All caught now. None planted in B.
- batch41 5223bf022: batch40 fceddef9a + A + B + lane 2's four fixes (cherry-picked without the Twins files). Runs 53177222249, 53177224728 (cancelled mine at ab488911e).
- Release 2: claude/lab-release2-reader41, on ab783019d: the four A commits and one that adapts them. 127 + 9 server tests pass.
- PR 435 (B, on #152), PR 391 (A, 7c67f8013). The copy out of the fork is not on 391, which has no fork.
- Local Mercurial isn't set up in new worktrees: 33 tests of real hg fail for that reason only.
