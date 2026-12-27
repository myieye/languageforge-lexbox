# Mutation testing of the FieldWorks sync, round two: notes

Branches: claude/lab-mutation-round-2 (this folder, never merge), claude/sync-mutation-tests-2 (tests, cut from claude/everything).
Working folder of the runs: /tmp/x/mut2. Worktrees: wt-mut (clean), wt-mut2 (throwaway, planted mutants).

## What round one's method missed
Stryker's safe mode removes every mutant of a method when one doesn't compile, and calls them all "CompileError". In the merge code
that is more than half: MergedTexts 140 of 245, MergeSync 122 of 249, MergedEntries 55 of 92, CrdtRepairs 30 of 56, CustomFieldsSync 24 of 51.
So these methods look covered and were never tried. `hand/hand.py` plants switchable mutants there (`M.Is(id)`, chosen by the variable MUT):
one build, any number of mutants. The lists are `hand/*.py`.

## Faster runs
`cov.py` finds which tests reach each mutant: M.Is logs each call with its time, and a serial run writes the times of the tests (trx).
`run2.py` then runs only those tests, the rarest first. A mutant takes 15 to 50 s instead of 5 min.
Stryker on LcmCrdt: leave out JsonPatchChange and Create*Change, and the random tests. Every test reaches them, so 711 mutants had not finished after 80 min.
A timeout never counts as caught: repeat it on a quiet machine. At most four busy processes.
