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
