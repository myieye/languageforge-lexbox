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
