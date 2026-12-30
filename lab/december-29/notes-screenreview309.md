# Review of #309 and of the combined rule: END STATE (Dec 29)
- Heads: claude/reviewed-mark-screens 9830db34c, claude/lab-reviewed-on-everything a0a90468d (has claude/everything 025d501a7 and #304 28356be51).
- Fixed in #309: Undo lay where "Mark reviewed" had been; review only loaded in projects that review; Undo took a newer mark by somebody else; definition matches weren't counted as left; activity showed a mark as JSON.
- Fixed in lab: a merge or move that takes a component's or variant's link to another word (LinkEnd in ReviewQueries); names on variant links no longer look like a change of the open word (same-content.ts); lists in EntryRestoreTests, ReferencesTests, MergeChangesTests, EveryWriteTests.
- Tools: /tmp/run/r309/ShortHistoriesLab.cs (all pairs of 33 operations, put into LcmCrdt.Tests/Reviews, env SH_*), SpeedLab.cs, plant.py, plantc.py, start.sh (app on 5595/5596).
- Known, one extra look: a link that is already deleted still counts when its former word is merged or moved.
- Open: Undo after a second mark forgets the first mark; no shortcut for marking from inside a field (Ctrl+Enter is taken by lists and comments); no phone tried.
