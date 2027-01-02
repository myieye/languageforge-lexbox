# Speed with 21,900 words, December 31 (lab, never merge)

Develop a4187395b beside claude/lab-batch33b-lane2 81119d2aa. Release builds, made-up data, a fresh copy for each run, three rounds, the machine to itself. The generator and measuring program are those of claude/lab-speed29.

- `gen.sh`: develop makes a FieldWorks project, imports it and adds 40,000 commits by eight people. `upg.sh`: the combined app upgrades a copy and adds variants, reversal entries, custom fields and review marks.
- `gen2.sh`: the same with a shorter history, but with pictures and empty examples. **The first data has neither.**
- `ab.sh`: the backend alone, `results/backend.txt`. `rounds.sh` and `screen2.mjs`: the app in Chromium, as a CRDT project and as a FieldWorks project opened directly, `results/screen.txt`. `ms` there ends when the last answer for the list is there, so "first key" includes the two searches of "Already in the dictionary". `cold.py`: first and later calls.
- `sync-late` in `backend.txt` isn't a fair comparison: the combined data has 337 newer commits (34,000 changes) that must be replayed. Without them it takes 6 to 7 s instead of develop's 13.5.
- `soak.mjs`: searching, opening, editing, scrolling and changing pages for 18 minutes.

After the fix of #190 (772b2fe00): `results/screen-after-fix.txt`.
