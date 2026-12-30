# notes-losttext (start 13:42), claude/lab-lost-text on lab-reader25 + lab-ci25

- A: 2/252 and 2/253 fail the same on ed81b7891, so older. Shortest chain: FieldWorks writes a custom text on a sense, all sync, somebody uses "Restore this version" on that sense from before the text. 253: the same after another sense with the text was merged into it. Rule of #302/#325 (dialog shows the text going, undo brings it back), not a concurrent merge. Test now takes out exactly the texts that the dialog showed; 24 cases in RestoredCustomTextsSyncTests (entry/sense, writer, merger, known or not): pass, unknown texts stay, undo brings back.
- 400 more histories: /tmp/run/lt/loop.sh, results loop.txt (seeds 1 and 2, 300-499).
- Random histories run on CI instead (slots were full 20 min): throwaway branch claude/lab-lost-text-random, run 52767298779, 300-539 for seeds 1,2,3 = 720.
- B: claude/room-between-items on develop (worktree lost25-dev). Middle first is wrong inside DiffOrderable: a parent sense must come before its subsenses (FwData and #308). So BetweenPosition says MoreToCome (not stored) and the picker shares the space. Pictures not covered: position picked in replay from a stored change. Red: worktree lost25-old and throwaway claude/room-between-items-red on CI. Local queue /tmp/run/lt/q.sh -> q.txt.
- B red 8/8 on develop (order differs from item 53-55, FieldWorks' own order changed), green 8/8. Draft PR #383, merged into the lab branch. Then q2.sh: lab branch tests -> q.txt.
- Remote branches can't be deleted from here (403): claude/room-between-items-red and claude/lab-lost-text-random are throwaway.
- Lab branch 2247bc97b: 92 + 39 + 14 targeted tests pass. #383 CI green. CI random run 52767298779 green, 720 histories. A local failure at 2/302 was my own: two processes in one bin folder share FwLiteSyncFixture; 302 passes on CI.
- Records of #325 and #383 updated.
- Open: full CI of the lab branch, order of >50 new pictures, one item per sync in the same place (#17), a second reader for #383.
- END.
