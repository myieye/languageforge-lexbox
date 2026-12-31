# Judge of the last 249 replays, and second run of the first 272

State 13:10 UTC. Branch claude/lab-replays-3, worktree /home/user/wt/replays. All pushed up to 91169e5b5.

## Decisions (each from the files of both commits)
- Sorting rules (25bfade147cb, 8cb3a3e2f8c0): the stored change of both was read from the database: only IcuCollationRules of th, an analysis language. No exception. The replay now says what has to happen: FwLite takes over the rules of the FLEx project it is synced with. No repeated change (second sync empty). The order of words changes once, when the rules arrive.
  - PRODUCT FAULT found by questioning the design: a writing system deleted in FieldWorks comes back (3204) without its rules when the machine has no copy of its settings (FwHeadless started again), and then FwLite loses them too. Fixed, fc511667a, SortingRulesSyncTests (failed first).
- Fonts (8 of the 20, 13 older): PRODUCT FAULT, small: the new font had no "default" mark in the file, only this machine's settings knew. Fixed 879f12049, AnotherFont_IsTheOnlyDefaultInTheFile (failed first). Old-format files: the only font without a mark is the default too, the check was wrong (91169e5b5).
- Homograph numbers (e861825e69ec 0 and 2; f188666e6051, a26ee69f958b): FLEx left them. No exception: the check requires that a wrong number gets right and the order stays.
- Reference that links nothing: no exception, the check requires it to stay as it was. The proposal said of 25bfade147cb/8cb3a3e2f8c0 "entry in both commits": wrong, the entry is new.
- Accepted, on the list as judged by an agent: ddab6594f395, 66d4ece1d2ad, 5624239f198a, ad3472e8d25c: reference with a type and no components is only emptied. Own finding name, so an edit that doesn't arrive at all is red.
- f84968209677 in a full run was red: the general test repeated the merge backwards, which no server does. It has two tests of its own; taken out of the general one.

## Planted faults (env PLANT, built apart, not committed): all three red
rules stay (25bfade147cb), number +2 (e861825e69ec), type not taken out (ddab6594f395).

## Second run
- /tmp/run/r4: first 48 on 6692df15c with the old list: all as listed, except f84968209677 (above).
- /tmp/run/r5: loop.sh, st.py shows the state. bin2 = 91169e5b5. Order: the 20, then those whose list lines changed, then the rest. Container restarted 13:03, loop started again.

## Open
- Fixes: #200 at 8d80d1b96 (sorting rules, body updated), new draft #420 at f5972756d (font, on develop). Both pushes start the usual pull request CI, not looked at. Both merged into the lab branch.
- Finish the run: /tmp/run/r5/loop.sh, then /tmp/run/r5/page.py writes lab-notes/replays.md. bin3 = the last commit with a changed list (5f0db1e9c379 taken off: its references have no type).
- DONE 15:43: second run complete, 272 of 272 green, 20 of 20 judged green.
