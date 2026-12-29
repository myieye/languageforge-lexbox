# versionreview notes (started 09:22 UTC)
Worktree /home/user/wt/versionreview (branch claude/restore-version).
## Own risk list (written before reading tests, description, notes-oldversion)
1 whole-object restore silently overwrites newer edits in other fields
2 which-version rule depends on later edits: same kind of line gives before or after
3 check of snapshot id and write aren't atomic: a sync between them
4 text in a writing system that was deleted since -> bad data / sync throws
5 morph type restored over a stem/affix swap in FieldWorks; lexeme form ends in wrong form
6 formatting: compare by plain text only; formatting-only change = no restore / old runs with ws ids
7 media: audio value / picture file gone
8 POS, domain, publication, complex form type deleted since; or deleted and re-created
9 translations: missing ids, moved, doubled after sync gives id
10 pictures moved or deleted; order; caption loss; doubled
11 commit with several changes to one object (import, merge): rows of same commit, "this change" is whole commit
12 opaque change: before==after; snapshot misleading
13 viewer without write rights calling backend
14 merged/deleted/undone word or meaning; parent deleted
15 unsaved typed text in editor under the dialog; editor writes old text back after restore
16 rapid clicks: plan of another row
17 slow save: closing, back, double click; error -> stuck
18 long histories: two replays per click
19 homograph numbers after lexeme form restored
20 fwdata sync second round not empty (empty strings, NFC, order of publications)
## Decision (10:00): the smart button makes versions unreachable (create; note A; citation B; note C -> line 3 offers "before", B's version can't be had) and its label changes with later edits.
New: two fixed buttons. "Undo this change" = only what that change touched goes back (newer edits elsewhere stay; every lost text was crossed out by some line, so any single text is reachable). "Restore this version" = always the version after. Tick boxes rejected (more parts; not needed then).
Lab: hide "Undo this change" on merge commits (Undo merge is its own).
Plants run in /home/user/wt/versionreview-plant with env PLANT=n
10:20: code+tests written in worktree (uncommitted then). Found real: late answer of another row removes the buttons (fixed, signal.throwIfAborted). MorphType left out (base: FieldWorks doesn't take it; #149 has SetMorphType -> put back there). Line "MorphType = version.MorphType, //TMP" must be removed after proving it fails.
First five plants (old code): all caught (6th was equivalent). Second set of 8 in the new code: /tmp/run/versionreview-plant2.log. Real results: /tmp/run/versionreview-all1.txt.
MorphType flip-flop proven by MorphTypeChangedInFieldWorks test with the old line -> second round (1,0).
2000 edits: 9-12 ms per line. PR text: /tmp/run/versionreview-desc.py
10:00 real time: fixing dead publication dropped by an unrelated undo (random seed 10). f8f77119c pushed; lab merge in worktree uncommitted
pushed 2nd commit; Devin launched on it; CI dispatched; running versionreview-last.sh (lab tests, plants, 60 random). Then: commit lab merge, push lab, dispatch CI there, PR body via versionreview-desc.py
19a2513f4 pushed (translation id fix), lab pushed. Remaining: CI both, PR body, lab extra checks
10:35 UTC: 302 at 4ec82ced7, lab at 3ad97c9dc, real app tried, PR body updated; only CI pending (then set 'CI still running' in the record)
DONE: CI green on 302 (4ec82ced7) and lab (3ad97c9dc)
