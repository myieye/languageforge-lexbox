# Own risk list (written before reading tests/description)
1. Edit from version <= current that throws because it builds on a skipped change -> sync stops for good (can a peer at <= current author it? relay, rollback, deterministic ids, server older/newer)
2. Damaged or under-versioned change: stops pull AND push. Can released data hold one (old `$type` removed, authored 0)? FwHeadless blocked for good by an unregistered type of version <= current
3. Old builds dropped nested unknown properties before storing: replay after update can't restore them
4. RememberSkipped: remembered only by this build; DB made by builds before it; rollback to them and back
5. Reconcile failing after the update: FindSkippedChange throws / app opens with old snapshots
6. Kill between storing and replay; between reconcile and version write (one transaction?)
7. FindSkippedChange stale: harmony sync during a merge; after Save, before the project snapshot
8. Refused merge: FwData in memory changed, saved on dispose or by the next job? CRDT writes already made?
9. Skipped change on deleted entity / superseded: stays blocked (safe)
10. Cost: json_extract over all changes 2-3x per merge, replay in memory of everything newer; 200k
11. Other writers to FieldWorks/snapshot: regenerate-snapshot, FwLiteProjectSync CLI, LcmDebugger, media sync, lexicon routes, project creation
12. Media sync left out for long: pending rows, deletions afterwards
13. New project: import with stored version missing -> check throws
14. Skipped creation, then the same id created by a readable change (canonical ids)
15. onlyHarmony then regenerate then merge
