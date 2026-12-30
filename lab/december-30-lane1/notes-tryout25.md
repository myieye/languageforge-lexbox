# notes-tryout25 (start 11:33)

Worktrees tryout25 (new, claude/lab-tryout-25), tryout25old (develop). Harness: scratchpad to25: new.sh/hs.sh/app.sh <dev> <new|old> <world>, stand-in server :5891 (Postgres :5449), vite 5870 new / 5871 old.

- P1 OK: project made by develop with unsent changes + saved view/list mode: same after the update; prefs kept. Both edited (merge, custom fields, variants, reviewed, read-only view, default view, subsenses from FW, old deletes/reorders among them), old updated: 0 differences, .fwdata same, second sync 0/0.
- P1 what the old one sees: merged word stays there, survivor without what came (gloss "house", no example); changes shown as "Unknown"/"Preview not available". What it types into texts of the merged word stays hidden (known limit); new meanings/examples do arrive at the survivor.
- P1 view edited in both offline: field that the new one added is gone (list of the last writer); read-only mark kept.
- Mixed old/new soak seed 11 (6 rounds, B updates in round 4): nothing lost, replay same. P2: 15 words by photo+voice on a phone all saved right; list shows 14 equal rows 'Recorded word' (no picture, no play button). P5: RTL, Adlam, Thai, stacked marks, 4500 letters, composition with syncs meanwhile and Next word: saved and same in fwdata.
- !! soak seed 77 (B updates in round 5): A and B differ in homograph numbers of 5 equal words, each same after its own replay
- FAULT 1 (wrong data, for ever): new CreateEntryChange leaves HomographNumber out; develop's build stores it as 0; after its update it doesn't number such words: devices differ, also after replays. Kept world: worlds/_homo
- FAULT 2?: two variant links of the same pair in Lite (nyama variant of nyumba twice): the sync with FieldWorks throws 'same key' (seed 304). How can people get there? -> no: only my harness handed in the same link twice; Lite drops repeated links
- FAULT 1 FIXED f8f53ece3 on claude/homograph-dynamic (#293) and lab branch; test failed first, 62/62. Verifying in the real app (soak 77 again).
- Soak 77 with the fix, real app: A/B 0 differences (5 before). All 119 kinds of stored changes go through develop's build unchanged (its JSON options, names and values compared).
- Linguist lab (new LinguistLab.cs: variants, components, merges, undo, restore, older versions, subsenses/allomorphs/moves in FieldWorks, FW project opened directly; replay, all devices, fwdata, second sync): seeds 100-122, 200-229, 300-313, 400-410: no fault; the "gone" ones read: loops through merges, same field on two devices, or my harness.
- Look: view choice is saved by project code, so the same code opened as FieldWorks project and as Lite project share it (develop too).
- History line "Changed <custom field>" has no text, others show it.
- RTL project (ar): fields have no dir: punctuation of Arabic sentences stands at the wrong end and text sits left, in the lists it is right (dir auto). develop too. Fix: dir=auto in the text fields.
- 6,000 words from develop's build: opening after the update 18 s with clear texts ('Still opening the project...').
- #377 claude/text-direction 8f9cdacbe, on lab too
- OK by hand: older version of a word with custom field restored, .fwdata same. The word's History leaves out changes of its meanings (gloss), and the dialog says first 'All fields go back', then that meanings stay.
- Default view with Word read-only: new word can be written, tasks for Word hidden; a recorded word can't get its text there (only 'Read-only').
- CI started by hand: claude/homograph-dynamic, claude/lab-tryout-25; #377 by itself.
- Soak 5 (8 rounds) and u5 (old build deletes/edits what the new one merged, then undo): nothing lost, 0 differences after the update, replay same.
- END 13:25. Lab head ea6beafd5. #293 f8f53ece3, #377 8f9cdacbe. CI of #293 and lab still queued. Processes stopped, worktree tryout25 kept, harness in scratchpad to25 and Tryout/scripts/t25.
