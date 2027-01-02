# bigproject (started 02:44 UTC, January 1)
Branch claude/lab-bigproject from dc16608e4. Worktrees bigproject, bigproject-old (develop a4187395b with the try-out harness). Work folder: scratchpad/bp, /tmp/bp links to it. Ports: A 5740 desktop, B 5741 phone 390x844, server stand-in 5748, Postgres 5749 (/tmp/bp-pg), Vite 5745/5746, repl 5747.
World "big": made by develop's build (mk.sh): 25,030 words, 500 pictures, 628 recordings, seh/ar/audio + en/fr, 6,000 single edits by two people over 400 days, 9,291 commits, 227 MB.
- Update from develop: 38 s (A), 49 s (B, with 60 unsent edits), message after 10 s. Killed 5 times at 4 to 27 s: starts over each time, then the same tables.
- Block 1 (long typing against three syncs), 2 (add words, 30 words of a task, kills), 3 (offline on both sides with 500 edits each in the same words, merge, delete, restore, older version, comment), 4 (1,500 FieldWorks edits): A, B, server, replay and FieldWorks the same after each.
- FIXED 96263ddc4, for #199 (claude/missed-events; the download check comes from claude/comments-mark-read): comments didn't become unread when the app stopped between storing and marking. Test failed first. Seen in the real app with a kill.
- Harness: integrity.py was quadratic (the 6 minutes of try-out 34); fixed in /tmp/bp.
- Block 5: robots on both devices (seeds 7001, 7002: 90 texts, none missing) with FieldWorks edits and 3 syncs beside them: all sides the same.
- FIXED 9f6d20bc9, for claude/start-without-fieldworks (it has HideUntilFinished): app stopped while it gets a project (folder or Lexbox) left an empty "lab" that opens with "Failed to load entries ... NotFoundException", and "already on this device". 3 tests failed first; killed again in the real app: not listed, second try works.
- FIXED (next commit), also on develop: after a project came from a folder, each of its senses and examples was looked up to tell a screen that isn't there: "Opening..." 145 s, of which about 110 s after the data was stored. 1 test failed first.
- Long word (40 meanings, 120 examples): 80 ms a key, 3.3 s to open (develop 80 ms, 2.4 s), development build.
- "Receive 1 change" 1.5 s is the stand-in reading Postgres again, not the app.
