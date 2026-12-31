# Late work on a merged word (started 02:50 UTC, Dec 31)

Branch claude/lab-late-text-on-merged, worktree /root/wt/late-merged. Scripts /tmp/run/late-*.sh.

- MEASURED (LcmCrdt, real API, 23 kinds x texts there or not x 4 orders; /tmp/run/late-table-before.md): new meanings, examples, example texts, pictures, comments, replies, domains, publications, links, edits of meanings that weren't combined: all are in A today in every order, undo brings them back. HIDDEN in every order: the word's own texts (note, literal meaning, citation form, lexeme form, its recording, custom fields), the own texts and part of speech of a combined meaning, reviewed mark. Undo brings those back.
- So only texts/pos are the gap. BUILT: LcmCrdt/Merging/LateEditsOfMerged.cs, option (b), no new stored type. After table: /tmp/run/late-table-after.md.
- Rule who acts: whoever sends its half second (sent/received of the sync tell that). Old app's edits: whoever merged.
- Not taken along: headword text (FieldWorks doesn't either), pos when both have one: author is told (event LateEditsOfMerged). Reviewed mark on purpose.
- Chorus control (TwoFlexUsersLateWorkTests, both orders): the merged word comes BACK with the late work, its unmoved meanings doubled, plus nothing in A. So FieldWorks loses nothing but undoes half of the merge.
- Random (LateWorkOnMergedSyncTests, 3 devices + FW, 60 histories x 40 steps, each person own ws): stayed hidden in a merged word: without 10, with 0. One text overwritten with (chain of opposite merges), 0 without.
- Found by it: a taken-along text dated later replaced what a third person wrote offline in the same field of A. Fixed: KeepBesideMerged (both stay, both directions).
- PR branch: claude/late-edits-of-merged on #298 (worktree /root/wt/late-pr): port without custom fields. Test filter LateWorkOnMerged.
- Coordinator (mid-task): at the end merge origin/claude/lab-batch31 (f1b4dfba8) into the lab branch, rerun my tests there; start NO CI; don't push to #143/#144/#302/#380.
- FINAL: PR branch claude/late-edits-of-merged 51d6af6c4f755922d13a1aefe364e6e9ef5a100a on #298 (draft PR); body /tmp/run/late-pr-body.md has tables, limits, who takes which file. Lab branch has batch31 merged (999a6750c), tests there 351 + 322 + 150 pass. 4 planted bugs noticed. No CI started.
- Same language for all, 120 histories: hidden 25 -> 3, overwritten 51 -> 56.
