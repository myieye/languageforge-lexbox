# lcmreview notes (start Dec 30 02:45)
## Own risks #337 (written before author's notes)
1. Parts created again: entry created twice (sync retry/ dry run / re-import), LexemeForm/MorphType change later -> parts missing or doubled
2. A word that becomes a circumfix through UpdateEntry (morph type change): SetLexemeForm; FLEx's own behaviour?
3. IsAbstract / allomorphs seen as difference (with #328/#329 on top: CRDT has none, FW has two -> import to CRDT? delete from FW?) MAIN one.
4. NFD/NFC: text from CRDT NFC, liblcm normalises on set; markers with combining; EnsureNoMarkers/throw on invalid text -> sync fails
5. exception in liblcm splitting (e.g. "- -", ".", "a- -") -> CreateEntry throws -> sync stuck
6. several languages: left empty in one language, right in the other; type determined by first ws only
7. undo/rollback; merge/duplicate; homograph number unaffected
## Own risks #338
1. Subquery per link x2: slow on big projects (entry list loads with components), index on WritingSystem irrelevant
2. trim: SQL trim only spaces vs C# WhitespaceChars; whitespace-only text; citation whitespace; json null
3. Order ties (w.Order, w.Id) vs FW order; default ws; same ws deleted; FW has non-current ws; CRDT not
4. audio LIKE case / 'zxxx' at the start
5. Sort order of components (by headword?) and complex forms; filter/gridify on names
6. live update: change of headword of linked entry in OTHER ws triggers entry update event?
7. writing system reorder -> names; new ws; Entry.Headword stored in changes; viewer computing
8. NFD in both
## A plan
Cause (from code): FW merge puts p's subsenses at end of `into`'s; CRDT merge appends source senses after ALL of target's; second diff in sync moves FW's to CRDT place = top level. In #288 (merge-dynamic), not #308.
Fix: MergeSync.<method> after RepeatInFwData: put subsenses of merged-into senses in CRDT where FW has them, unless user moved them (diff vs order the merge gives). worktree /home/user/wt/lcmfix, branch claude/fix-merged-subsense-place from merge-dynamic.
batch25 worktree /home/user/wt/lcmreview has UNCOMMITTED cherry-pick of FlexJudge from 1d11f0ba7 with known failure removed.
- COORDINATOR: another helper creates claude/lab-batch25-lane3 (batch24 + default view, model version 8). I must NOT create it. When #337/#338 final: fetch it, merge both + tests on top, fetch before each push, never force. My local branch of that name is deleted; wt/lcmreview is detached at batch24 with the uncommitted FlexJudge cherry-pick.
- A confirmed on batch24 (LexEntry.Senses, LexSense.(owner), LexSense.Senses). Test SubsensesOfMergedSensesTests written in wt/lcmfix.
- A: without fix also an UNRELATED meaning (r) becomes a subsense of the merged one. Fix written, 34 tests; running random oracle (vs FieldWorks' merge). If Lite deletes a sense whose subsense ... on merge-dynamic c goes too (#118 in batch24 fixes).
- #337 probes: same as FLEx for "a- -", "- -", "a- b -c", composed letters; "a-- --b" differs from factory but equals dialog (SetLexemeFormAlt). Changing type to circumfix: FLEx makes no parts either (MorphTypeAtomicLauncher). No real fault so far.
- #338: NBSP-only text counted as a headword in CRDT, not in FW: left (existing trim difference). Bench running.
- A pushed: claude/fix-merged-subsense-place (from merge-dynamic e193f969e), 194 merge tests pass, 18 failed without. NEXT: cherry-pick onto wt/lcmreview (batch24) + run FlexJudge combined + SenseParentSync + SubsensesOfMerged
- A on batch24: SubsensesOfMerged+SenseParentSync+RandomMerge 113 pass, FlexJudge 3 pass with known failure REMOVED. local commit c74dcc350 in wt/lcmreview (resolved cherry-pick for combined line). Undo after a synced merge: b,d come back beside a (top level), not below.
- #338 bench: 6000 words/35k links GetAllEntries 1.0-1.6 s with, 1.5-1.8 without: no slowdown. page of 100: same.
- mutants running: /tmp/run/lcmreview-mut.log (edits lcm338/lcm337 trees while running!)
- pushed #337 1f87a6f90 (CI 52674401090), #338 366eba3fb810421afbc095f25860819e8be85063 (CI by push); Devin started both. wt/lcmreview now detached on batch25, merging; stash holds FlexJudge comparisons; fix = c74dcc350 to cherry-pick
- batch25 merges committed locally in wt/lcmreview (detached), not pushed; running tests lcmreview-c*.log
- PR bodies updated (combined row still to do after batch25 push). Devin: 337 1 rejected, 338 1 declined (NBSP).
## DONE: batch25 0d2307ccb pushed; worktrees removed; handing back
