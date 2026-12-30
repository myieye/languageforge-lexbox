# notes-replays (start 14:25), claude/lab-replays on 8fd9eb162

- Filter DisplayName~commit also runs the neighbour (before: commit); use `DisplayName~after: "commit`. Runs use a copy of the build in /home/user/wt/replays-bin, scripts /tmp/run/replays-*.{sh,py}; replays-raw.py/-w.py/-v.py show what FieldWorks did to objects, without texts.
- False alarm of the check itself: "DateModified (nothing else changed)" for LexEntry (c53a530d84e1, 416f0dcfee43) and ReversalIndex. The object did lose something: a variant link or a reversal entry's sense that FieldWorks deleted. WithoutDeleted hid that change. Fixed in RawComparison with tests.
- Empty LexEntryRef: FieldWorks' empty complex form / variant refs (no type, no target) aren't shown in Lite, so creating or deleting one stays behind.
- 15:45: the 20 are traced, reasons in /tmp/run/replays-manual.json, /tmp/run/replays-gen.py writes the list entries. No loss so far, one false alarm in the check. Variant type of a word whose main entry is deleted goes in FieldWorks (decided in #168, tested there).
- CI for the check fix on #132's branch: throwaway claude/lab-replays-132, run 52777592652.
- r2 = 60 new replays, /tmp/run/replays-r2.log, slow (about 1 a minute).
- #132: check fix 84672d633 + list 230ccdb68 pushed (develop has the same false alarms: 2612c66affb0, b6e15dc63109, a57a55e0f7d1, 4cebe65071e9). Throwaway branch claude/lab-replays-132 could not be deleted (proxy refuses), it can go.
- End 16:45: 60 new replays, 5 older ones again, all 152 replayed ones clean or on the list; lab-notes/replays.md has them and the 369 left. r4 and r5 confirm the new list on 11 commits. #132 CI: Sync checks green at 230ccdb68. CI of claude/lab-replays at 5ffda888a: run 52792135317, not finished.
- Open for a person: sync deletes a variant's reference, with type and comment, when its main entry is deleted (#168 chose it; FLEx keeps it). An emptied complex form reference stays in FieldWorks.
