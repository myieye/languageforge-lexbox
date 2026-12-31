# notes-batch31 (start 02:27 UTC). Worktree b31 cut by me from 8f2940bd3 (it did not exist). logs /tmp/run/b31
- merge of harden399 resolved (theirs: api: null), one call in NotesInTheIndexAfterMergesTests fixed; not committed until built
## My own risk list (before reading notes-harden399)
R1 word added while nobody is signed in, then sign-in while open: does the stored word get its user, or can the next user take it?
R2 half-typed text and kept recording: same
R3 the user changes while the project is open (A out, B in): A's text relabelled as B's?
R4 user known later than start(): owner's own words are not found
R5 hasDrafts reads sessionStorage = only this tab: text in another window isn't named before deletion
R6 another window goes on storing after the deletion: turns up in the new copy
R7 the check before the dialog hangs or is slow (IndexedDB blocked, 20 MB recordings read whole)
R8 warning about another user's work says "open the project to save it", which can't work
R9 deletion fails halfway; app stops between delete and forget
R10 other per-project storage not in the list (recents, plugins, saved views, pictures)
R11 unsaved-entry (autosave) by user?
R12 fixture: a difference where viewer finds nothing and backend refuses is asserted as "known": text lost?
R13 required params: other wrappers/implementations that pass a constant
- 02:50 merge pushed; point 3 done on the lab: custom field (#303 screens; note comes from #185's guard), caption (#167, where mergePicture is; not #238/#185), part of speech rename (#157), plugin change approved late (#336). Each test red without the fix. vite of mine: port 5531, pid in /tmp/run/b31/vite.pid
- Looked at, no fault: translations (same guard; with the draft of a first one too), note of a variant link (the app can't edit it, always empty), merge screen (checks for changes before saving), tasks, restore version (current snapshot is compared). Open: plugin source edited by two people: the later save replaces the other one, nothing said; name of a custom view: same.
- 02:55 Planted 6 bugs, all red: adopted word keeps no user; deletion by prefix; recordings of everybody; half-typed word of another user; notify wrapper passes onlyIfUnchanged: false; captions left out of the backend's comparison.
- Faults found and fixed: R9 deletion that fails after the database is gone left the unsaved texts and the project in the list (unsaved-on-device.ts deleteProjectAndUnsaved, #167); R8 wording; R5 another window's session storage (combined, needs #225 + #167).
- R1/R2: real downloads have the user from the start, projectData is a snapshot per opening. R3 open: signing in as somebody else INSIDE an open project keeps the old user until it is opened again. R7: 12 recordings of 20 MB: question comes 0.7 s later. R11 stays open (autosave edits in session storage).
- 03:05 Real app + backend (FwLiteWeb, port 5631, analytics off, own data folder) at 1280 and 390 px: word of another user stays hidden, question warns, deletion while another window has the project open leaves nothing in either window, two windows on one gloss: note shown, own text wins. No page errors. App stopped. Custom field and caption only in the demo.
- Next: port to #303, #167 (then up: #185 #390 #400? #186 #354 #251 #365.. as harden did), #157, #336; docs; #399 table; #316/#349/#355.
- lesson: a dev server that was running while its worktree changed branch gives false red tests (two copies of a module); restart it (03:22)
- 03:36 PRs pushed: #303 01efecdf8, #336 735eb0b4d, #157, #167 03571e2bb, merged up: #185 04874a464 #390 65157952c #400 705f20e26 #186 46df0cbf7 #354 129ef4ed1; R9 also on #251 0db0b47fc and #375. #321/#325/#397 NOT given the newest #303: they were behind already (conflict in the model snapshot).
- Worktree b31p (mine) for the PR branches, local branches b31/*.
- 03:45 coordinator: also merge lab-reader30 (101c25566) and lab-reader30-lane2 (64b73f4ad or newer), compare first; NOT lab-shipped-setting
- 04:10 reader30 + reader30-lane2 merged; tests green (LcmCrdt 81, MiniLcm 93, FwData 14, vitest 2309, playwright 108). Coordinator: now merge lab-shipped-setting c93dded4a + #143 ad2cf7b9c as last, targeted tests, push, start the 3 CI workflows, cancel run 52896895725 if still queued, write b31-section/rows/changed.md, hand back
- 04:16 DONE. Final f1b4dfba8. CI: FwLite 52899515067, API 52899517720, everything 52899520136; 52896895725 cancelled. b31-section/rows/changed written. #399 (table), #303 #157 #167 #336 descriptions updated. Backups of the bodies in /tmp/run/b31/bodies.
- Open: plugin code / custom view saved by two people; sign-in inside an open project; #321/#325/#397 lack newest #303.
