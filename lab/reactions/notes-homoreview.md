# homoreview: independent review of homograph numbers and lookup by key (started Dec 28, 21:06 UTC)
Worktrees: /home/user/wt/homoreview (branch homoreview-local -> push to claude/homograph-dynamic), /home/user/wt/homoreview-harmony (-> claude/lookup-by-key)

## Own risk list, written before reading tests, descriptions or notes-homograph
H = Harmony lookup, R = reaction, S = sync, J = JSON/versions
- H1 hash equals a real id: delete cascade would drop a reference. 128 bits of SHA-256, not a real risk; but an app that uses a *deterministic* id of the same construction? no.
- H2 RemoveReferenceChange checks prevSnapshot.References: fine unless id = hash.
- H3 object moves from key a to b: old snapshot still matches the CandidateFilter; only newest may count. In batch: SnapshotIndex never removes.
- H4 a key that changes twice in one cascade; object found by the key it got earlier in the same cascade (_staged).
- H5 late commit: baseline view upToInclusive must use keys as of then.
- H6 deleted objects have keys; includeDeleted.
- H7 older db: snapshots without keys until model version rebuild. Rebuild interrupted. App that adds keys without a version: silently finds nothing.
- H8 WhereTypeName cached in DbSnapshotView: mutation of the returned entity by a caller would now live on; view reused after commits?
- H9 IChangeContext.GetObjectsWithKey is a default method: test doubles / wrappers that don't forward.
- H10 duplicate keys, null keys, invalid surrogates (all become U+FFFD: false match).
- H11 custom adapter that doesn't forward GetLookupKeys silently loses keys (default interface method).
- R1 LibLCM's key: NFD vs NFC. Lite compares raw strings.
- R2 "???" headword; whitespace; audio; ws code case.
- R3 ties and 0,0; gaps; sole homograph with number 2.
- R4 deletion via delete cascade, merge, undo merge, restore at place; two entries changed in one cascade (queue is FIFO: SetHomographNumber of the first runs after NumberHomograph of the second).
- R5 a commit that renames and writes a number in one JSON patch or in two changes.
- R6 old apps' changes before/after; mixed groups; new create read by old app (number missing -> 0).
- R7 morph type SecondaryOrder changes; default vernacular changes; entry before any writing system exists.
- R8 order survives: rename away and back; delete/restore.
- S1 HomographWs in FieldWorks differs from the default vernacular (user says "no" to renumbering): Lite's group is another one. Chosen order lost?? ToCrdt writes 0 for an entry alone in Lite's group, then ToFwData sets 0,0 -> liblcm numbers in its own order.
- S2 homographs through an allomorph's morph type: same as S1.
- S3 sync stopped between CRDT writes, FwData, snapshot save.
- S4 both sides changed the group: FW order + Lite additions.
- S5 entry deleted on one side, edited on the other; entries whose merge was refused.
- S6 dry run result says other numbers than the real run.
- S7 number changes counted as sync changes for ever.
- J1 the two dynamic types stored by accident (authored) -> must fail.
- J2 CreateEntryChange.HomographNumber null not written; old app default 0.
- J3 model version shared with links (unreleased) ok?
- P1 full scan per lookup.

## State 22:15 UTC
- Pushed 7a99cfa42 (lexbox), 8c45d4c (Harmony 19). CI started: Fork FwLite 52396014398, Fork Harmony 52396036257.
- Fixed with failing tests: (a) FieldWorks' chosen order lost when it numbers by another writing system (2-1-3 instead of 3-2-1); (b) a word restored in Lite lost its first place when FieldWorks changed the others.
- Index (TypeName, EntityId, References) in Harmony's model + LcmCrdt migration IndexSnapshotLookups. Numbers: /tmp/run/hr-idx-*.txt, hr-imp.txt; harness /tmp/run/keep/IndexHarness.cs
- Event: GetEntriesChangedWith in the notify wrapper. The word LIST already read all its rows again on any event (EntriesList.svelte), only an open word was stale.
- Planted bugs running: /tmp/run/hr-mut.py -> hr-mut.txt (worktree hr-mut, remove later)
- Open: merge claude/merge-dynamic (eaec9ab71) if the other agent hasn't; Devin; descriptions.
- 22:55 merged merge-dynamic 7b0ab438b up (a homograph test's expectation changed with the new delete rule: a1 c2). Told nobody else; the mergeformat agent has nothing left to merge up unless it pushes more.

## State 23:20 UTC
- Heads: lexbox aa50ebe2f (merge-dynamic 3a70fba68 is in), Harmony 8c45d4c. Descriptions updated. Devin run on both (01fdad181: 1 severe, right, my own removal of the GroupOf check; fixed c05f7e386. Harmony clean).
- Planted: 9 on lexbox + 3 on Harmony, all noticed now.
- Waiting for CI Fork FwLite / Fork Harmony on aa50ebe2f. The WebKit entries-list tests fail at random (other test each time; no viewer change here).
- Clean up: worktrees hr-mut, homoreview, homoreview-harmony; /tmp/hr-*.
- 23:18 UTC, from mergeformat: at 23:15 I overwrote the description of PR 293 with an older text by mistake, and put your /tmp/run/hr-293.md back right after. If you changed it after 23:12, please write it again. I pushed nothing to claude/homograph-dynamic.
- 23:35 UTC DONE. CI green at aa50ebe2f (52406176933, 52406180903). Worktrees hr-mut removed; homoreview ones removed too.
