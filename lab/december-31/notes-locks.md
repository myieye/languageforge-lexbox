# locks: own risk list (written before tests/PR texts)
1. liblcm's own save timer commits on a timer thread, outside our lock
2. ProjectLoader / other direct action handler use
3. Quit while the FIRST load runs: Dispose swaps the dictionary, load lands in the new one, never closed
4. Read then edit on one thread -> LockRecursionException (upgrade)
5. lazy enumerables returned out of Read / outside any lock; paging and counts
6. lock order: project usage lock -> edit lock (close) vs edit -> usage lock
7. edit whose action awaits: rolled back, then goes on outside UOW
8. Save after close: Unsaved flag, writing systems save throws before Commit
9. rollback fails / action throws in nested edits: Unsaved, half-made edits visible
10. writing systems changed outside UOW
11. merges, undo, custom fields, rows, reversal in the combined app: check-then-edit outside the lock
12. UI thread blocked; SynchronizeInvoke needing that thread
13. eviction while a sync enumerates
14. starvation/convoy: long readers + writer blocks all
- 07:41 coordinator: batch32-lane3 on the fork had 0d93a75b1 (viewer test races); merged locally before any push. No force-push. CI of a81952959 green except one of those tests.
Faults fixed: #408 29fc534a9 (first load running while quitting), #296 671a85670 (two creates, one id), #409 a2dc4fef9 (small lists), #228 39944f2fe (404). Test only: #409 b89da9ff6 (nested read), #410 6bf9f97f6 (failed save).
Ruled out: liblcm's idle save is kept apart from edits by its own state lock (UnitOfWorkService.CurrentProcessingState).
Known limits: a second delete of a word that waits is an error, not OK; single example/picture/part of speech and what an edit returns are read outside the lock; closing whose writing systems can't be saved lets a waiting edit in between; liblcm reports a failed disk write only after the answer.
Mutants: M2 now covered twice, so unnoticed; M3 M4 M4b noticed; M5 hung (run was killed), new test notices it.
