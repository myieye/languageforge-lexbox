# hour41: an hour of work on two devices (started 04:19 UTC Jan 1)
Worktree /home/user/wt/hour, branch claude/lab-hour-41 from c99882f93. Work dir /tmp/run/h41 (env.sh, seed.sh, app/, tryout/, T/worlds/hour). Scripts: backend/FwLite/Tryout/scripts/t41
Ports: stand-in for Lexbox 6148, postgres 6149, A desktop 6140, B phone 6141, repl 6147
- Data: 30,030 words by HourLab.cs (pictures 300 of 0.7 MB, 2,000 recordings, custom fields, variants, reversal, 1,000 comments, 3,000 commits of history)
- 04:51 UTC the hour runs: node hour.mjs 41 60 10; out in /tmp/run/h41/out/hour-41 (log.txt, measure.jsonl, ledger.json), screenshots /tmp/run/h41/sh. Smoke runs 900-902 ended equal everywhere.
- F1 (develop too): LinqToDB logs every statement with its texts at Information in FwLiteWeb and Maui (60 MB for a first download of 30,000 words). Fix: LinqToDB=Warning in appsettings.json and DefaultConfiguration.
- F2: history/activity 'Changed Translation to <the example sentence>' instead of the new translation (edit of a translation, UpdateTranslationChange)
- F1 fixed 9b321dcbb (Maui part not run here), F2 fixed cde8fd996
- Coordinator: finish the running hour, then big project: Wi-Fi sync between devices, FieldWorks project opened directly, reviews, plugins (beta). Read notes-bigproject.md on claude/lab-batch36 first
- 05:07 first run stopped after 10 working minutes: my measuring threw (fixed). 05:09 goes on as seed 42 for 50 minutes, with the texts of 41 in the check (LEDGER)
- F3 is known and has a test (d61d6696a): an undo or merge replaces a text it did not have yet
- F4: text in the field with the cursor is lost when the tab is closed / app killed 200-400 ms after the last key (4 of 4). To check: a real closing of the tab, and how long until it is saved without leaving the field.
- Harness: files-table.json race between uploads and FieldWorks sync = "not at the server" for a few recordings (not the app).
- F4 checked: a real closing of the tab saves; only a crash/kill loses the field with the cursor, however long ago it was typed (nothing is saved while the cursor stays, 18 s waited). Known design (durable drafts was tried in claude/lab-durable-drafts)
- 05:16 second part: app2 = build with wifi-on-linux.patch and my fixes; app3.sh E 6143, F 6144 (copies of A, B), D 6145 (the .fwdata itself); repl2 on 6146
- 05:30: checks at 10 (seed 41), 10 (seed 42): A = B = server; FieldWorks the same but 5 media that my stand-in lost (files-table race). Every missing text explained (deleted word/meaning, typed over, killed while typing, same field on both devices at once = known).
- Wi-Fi sync E<->F, 8 min, 190 texts, both busy: lines identical, 5,750 commits. Reloading the page ends the session without a word (small).
- FieldWorks project directly (D, 15 min, one-D-1): only the texts of 2 kills missing. Cold open 26 s at load 22.
- 05:50 coordinator: also trace tests/ui/drafts-killed.test.ts:162 in WebKit (run 53093013489, /tmp/run/wk.log); merge claude/lab-batch36-lane2 6699b82a0, IndexedDB drafts. F5: title 'Untitled' for recorded words (test + fix in the tree); F6: messages lie over Add meaning/example (describe)
- 06:02 drafts in WebKit: traced. Draft is written in beforeunload, but only to IndexedDB; page is gone ~35 ms later and the transaction is cut (probe: 3 of 6 lost, rows empty; test:162 3 of 4 red here). Not the lock, not the test. localStorage from beforeunload/unload is kept 8 of 8 in a bare page (gap.mjs). Cure being written in kept-drafts.ts: a synchronous copy in localStorage until the transaction has ended, taken over at the next start.
- 06:12 draft fix committed (kept-drafts.ts), red/green in Chromium by cutting the write; WebKit :162 was 3 of 4 red, now 5 of 5. Running: pw2.log (drafts tests in both browsers)
- explain.py explains every missing text of check 30 (75: 60 deleted, 6 typed over by the other at the same time, 10 killed while typing)
- FINAL 06:50: hour done (README in scripts/t41 has the table). CI Fork FwLite see the newest run of Fork FwLite on claude/lab-hour-41. Open: F6 messages (bottom right) lie over Add meaning / Add example / Add picture for 30 s or until closed: room below the last button? Reload ends a Wi-Fi session without a word. Opening a FieldWorks project shows grey rows without text for up to 26 s.
