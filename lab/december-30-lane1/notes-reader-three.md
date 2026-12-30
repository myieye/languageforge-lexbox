# notes: reader three (start 15:17)

- worktrees r3 (claude/lab-reader-three, from lab-lost-text), r3-293, r3-383, r3-308 (local branches of the same names push to the PR branches)
- Lab merged: homograph-dynamic, faster-link-lookups, room-between-items, subsenses-read-only, lab-old-rewrites. Head 97965f668.
- Risk list A, before the tests: real 0 from FieldWorks (import, sync); half-way import; other callers of CreateEntryChange (only 3, all in CrdtEntryApi); restore of a version writes no number (keeps current); undelete emits once more, same result; merge keeps the target's number; create+patch 0 in different commits (harmless); batch of 10,000 is still commits of 100; other default writing system; morph types; first sync writes to FieldWorks.
- Risk list B: count too high only makes gaps smaller, order still rises; neighbour refused (lab looks at deleted siblings); equal old positions (#260); JsonIgnore and replay; pictures; descending copies of BetweenPosition that drop the count (all 6 checked).
- Risk list C: three levels, moved child with new parent, parent of the parent moves, a before p, remembered parents that stay after the sync (cleared by the next one).
- sena-3 (temp test /tmp/run/ReaderThreeTemp.cs.txt, log /tmp/run/r3-sena.txt): 1462 words, 108 numbered, 19 with a 0 beside the same headword (created with 1, then 0). Import, rebuild: 0 numbers differ. Next sync 0/0. Third homograph in Lite: 0 existing numbers change in FieldWorks; homograph of a single word: 1; delete the first of a large group: 6 (the rest of its group). Order of senses/examples/pictures/components: 0 words differ.
- FOUND B: more than 50 pictures lose their order (3 of 4 new cases red), new or moved from another sense. Fixed 3bd1bc3e0 on #383: ReorderSensePictureChange after the create, only if the position differs. Known to every old app.
- A, C: no fault. New tests: 8 wrong-number cases, 7 trees of three levels.
- Mutants: /tmp/run/r3-mut.py n, logs r3-m0..4.log.
- Undo of each fix: A 28 (LcmCrdt) + 4 sync tests fail, B 8 + pictures, C 7. Mutants: A 4 (3 noticed; the model version guard not: ZerosFromBeforeStay 7527ab998), B 4 noticed, C 3 noticed (one only by the new tree test, "pa").
- 20,000 words (4,000 homographs, group of 500): import 28 s (cpu 47), rebuild 16 s, add a homograph 20 to 30 ms, no number wrong.
- Local green on the lab branch: 182 sync tests (sena-3 live, import, second sync, merges, random homographs), 250 LcmCrdt (pictures, order, old build).
- Heads: #293 7527ab998, #383 2c7ce22a8, #308 2d7a261da (CI green), lab 460080e22. #362 only read (its difference in homographs is one typed lookup); it doesn't have the new tests.
- lab-batch26 has none of this yet: merge claude/lab-reader-three.
- Open: restoring a version of a sense with more than 50 pictures between two others still halves (VersionRestoreService). CI of the lab, #293, #383.
