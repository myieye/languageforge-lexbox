# breaker: independent risk review of dynamic changes (Harmony fork PR 17, lexbox fork PR 281)

## 1. My own list of what could break (written before reading tests, PR descriptions, author's notes)

Determinism / replay
- R1 Emitted changes depend on state at apply time. A late commit inserted earlier changes which entity states exist -> emitted set must be recomputed from the checkpoint; stale emitted snapshots from the previous replay must be thrown away (not left behind).
- R2 Reaction order: when one change sets off several reactions (or several entities react), the order must be deterministic (not dictionary/hash/DB order), else clients differ.
- R3 Reaction run twice: once in the incremental apply and again on rebuild, or once per changed-entity when an entity changes twice in one commit; non-idempotent reactions double-apply.
- R4 Reference index (who points at X) stale: built at batch start, not updated for entities created/moved inside the same batch/commit; in batched rebuild (regenerate) vs incremental.
- R5 Incremental snapshots != RegenerateSnapshots (different code path for emitted changes; snapshot of emitted change marked as root/not; IsRoot).
- R6 Emitted create id must be deterministic (derived from inputs), otherwise each client makes a different entity. Late commit that makes the condition false must remove the emitted entity; a late commit that makes it true must create it.
- R7 Emitted changes must not be stored as commits/changes (else synced twice + doubled), and must not affect commit hash / sync state.
- R8 Reactions on delete: order of removals (remove-reference vs delete; child before parent) inside one commit; delete + restore (undelete by later-arriving earlier commit); delete wins semantics maintained.
- R9 Loops: A reacts to B reacts to A. Unbounded cascade; one change setting off thousands (edit domain referenced by 20k senses).
- R10 Edits of missing entities: emitted edit targets an entity not created yet (arrives later) -> throw? skip? Then when create arrives late, replay must apply it.
- R11 Deleted entities: reaction edits a deleted entity (should it still update, so that restore shows right data?).
Projection
- R12 Projected tables != snapshots after emitted changes (emitted snapshot not projected, or projected in wrong order, FK failures, unique reuse).
- R13 Batch: deletes before upserts with emitted changes in the same batch.
Versions
- R14 Old clients without the reactions compute different snapshots from the same commits. Model version gate? AuthoredModelVersion carried? Rebuild on upgrade needed.
- R15 Old server (FwHeadless) without reactions syncs stale data into FieldWorks -> permanent wrong data in fwdata, then echoed back as real changes.
- R16 Serialized format: emitted changes must never be serialized; if they are, forever.
- R17 Snapshot rows from emitted changes reference a commit; pruning/`GetSnapshotsAt`/history views (activity) show phantom changes or crash on a null change.
- R18 Change with newer model version that throws on apply is skipped; emitted changes from a skipped change?
Lexbox
- R19 Links (complex form components) to a moved sense: entry id on the link must follow; deleted link must stay deleted; FW sync must not see delete+create (id kept).
- R20 Semantic domain copy on sense: edit of domain updates copies; delete of domain removes from senses; perf with 20k.
- R21 History/activity UI and `GetChanges` with emitted snapshots; sync to FwData (CrdtFwdataProjectSyncService) diff sees reaction results.
- R22 Bulk import speed: reference index per commit = O(n^2)?
- R23 Tests of #109/#217 bent.

Added after reading production code (still before tests/notes):
- R24 RowsTheReplayLeftStale deletes projected row of an entity the replay no longer creates; a live row still pointing at it fails deferred FK -> every sync fails.
- R25 DropStaged leaves _index entries; skipped cascade (newer version throws) leaves half state?
- R26 FollowedSense flag only lives in snapshots; AddEntryComponent emits a Delete of the "followed" link -> can a real user link get deleted (data loss) by a concurrent add?
- R27 Reactions ignore deleted holders (GetObjectsReferencing excludes deleted): a restored sense/entry shows stale copies.
- R28 Entry.GetReferences now lists publications/complex form types: delete cascade + index size; v3 apps differ until upgrade.
- R29 MissingEntityHandling/MaxCascadeDepth are replay rules but plain config: two apps with different settings diverge silently.
- R30 SameData uses default JsonSerializer on every source change (perf, and converter differences).

## State (updated near the end)
- Worktrees: /home/user/wt/breaker-harmony, /home/user/wt/breaker-lexbox (local branch breaker-dyn, pushed to claude/dynamic-changes), /home/user/wt/breaker-old (parent #267, throwaway harness only, nothing committed), /home/user/wt/breaker-mut (planted bugs, reverted).
- Scratch: /tmp/claude-0/-home-user/b15f2b7e-7f8a-53ed-9859-ef9d4f62643b/scratchpad (mut/results.txt, tv/*.dump, perf-*.txt, TwoVersionsHarness.cs).

## 2. Planted bugs in Harmony (full suite each, 742 tests): all 11 noticed
removal order (nested removals at the back) 1 test; removals unordered 2; emit dropped when the target is already queued 10;
batched rebuild index only of new entities 36; reaction run twice 5; row of an entity a late commit no longer creates kept 6;
no rebuild when reactions change 2; emitted edit of a missing entity throws 1; reference query unordered 1;
dropped cascade stays staged 3; index not updated inside a cascade 16.
Not planted in lexbox (no time).

## 3. Random histories
- Lexbox: LcmCrdt.Tests/Changes/CopiedDataRandomHistoryTests.cs. 3 writers, 2 readers syncing at random, 1 late download; deletes and re-creates of every source and holder, sense moves, links. Checks: all devices equal, rebuild equal, 7 tables equal snapshots, copies equal sources. In suite: seeds 1-3 x 70 steps (30 s). Large, once: seeds 10-40 x 140 steps, green.
- Harmony: author's DynamicReplayTests.ClientsAgreeWhateverOrderCommitsArriveIn now sized by HARMONY_HISTORY_SEEDS/EDITS. Large run: see end of file.

## 4. Judged
- Tests of #109/#217 that changed: not bent. #109: the link keeps its id (the maintainer's edit in place). #217: "an older app's description is kept" was right while there was no model version; with major version 4 every v4 app derives the small reference from the domain itself, and an old app differs only in its own snapshots, which nothing syncs.
- "Deleted links stay deleted, also when removed in FieldWorks": true when one side did both. FALSE when FieldWorks moved the sense and FW Lite removed the link before that sync: the sync added the link again. Test failed first (SyncTests.ALinkRemovedOnTheSideThatDidNotMoveItsSenseStaysRemoved), fixed in EntrySync (97564fb05). The parent has the same fault.
- Older FwHeadless: two real builds exchanged commits (tv/*.dump). The old one applies v4 commits without complaint, FindSkippedChange is null, it shows old names, old headwords and the link under the old entry until its update; after the update it equals the new devices. Its fix-ups (add new link, delete old) replay to one link. So an old server does what it does today, no worse. A check is possible in #267 (refuse to merge when any change has AuthoredModelVersion above the server's; Harmony already has that query in FindOldestCommitThatMayBeSkipped) but it would pause every project with an updated app until the server is updated, also for harmless versions. Recommended: no check, keep the release order (server first), which #267 needs anyway.
- Version 4 rebuild: needed (reactions, new references on entries, copies from current state change every sense and entry snapshot). A database that goes from 2 straight to 4 rebuilds once (ModelVersionService regenerates once for any number of new major versions). Two rebuilds only hit people who install the #257 release and later this one. Recommended: keep #257 as release 1 on its own (it cures loss that happens today, and is small); don't fold reactions into it. Every later release that adds or changes a reaction rebuilds everything again, so ship the reactions for links, variants, merging and homograph numbers together.
- Skip as default: with Throw one commit whose edit lost its target fails that sync and every later one, for every client (test ByDefaultEveryLaterSyncFailsTooAndBringsNothingIn). Skip logs and goes on, authoring still throws. Throw -> Skip later is safe, Skip -> Throw is not. Recommended: Skip as Harmony's default once any app emits a create; LexBox has none today and may stay on Throw.
- Width limit: depth 64 doesn't bound work: a change that emits two that emit two applies 2^n (test ACascadeWithinTheCapCanStillDoubleWithEveryLevel). A width cap would cut real work (a part of speech on 100,000 senses). Recommended: a cap on the total changes of one cascade, far above any project (a million), same rule as depth: authoring throws, replay drops and logs. Not built.
- Speed, FW Lite, 20,000 generated entries / 40,000 senses, one run, busy machine (parent -> this branch): import 103 -> 95 s; first sync 63 -> 43 s; full rebuild 42 -> 29 s; delete a semantic domain 50 -> 49 s (slow before too); rename a part of speech 0 -> 23.5 s, rename a semantic domain 0 -> 44.6 s. The renames replay on every device and again whenever an older commit arrives. Cause: one database command per emitted change. Fix in Harmony: DbSnapshotView remembers what a reference/type query returned (test SnapshotViewCacheTests failed first). After the fix: see end of file.

## 5. Two versions: done, see above. No fault found.

## End state (Dec 28, about 12:10 UTC)
- Harmony fork PR 17 head 6792d8b (42aca21 tests for the two design questions, 6792d8b DbSnapshotView remembers query results). Full suite local: 746 total, 0 failed, 3 skipped. Large random run 120 seeds x 50 commits green. Fork Harmony CI green on the lexbox copy (run 52288530368).
- Lexbox fork PR 281 head ebbb0ac5c: 97564fb05 (link removed in Lite + sense moved in FieldWorks came back), 01dab920a + 5515e5376 (random history test), 2a79b62bd + d08dd83e0 (Harmony copies, byte-identical), ebbb0ac5c (Devin: links that are gone are removed before entries sync). Local: SyncTests + EntrySyncTests + ComplexForm filter 89 passed, 1 skipped. Fork FwLite CI: run 52288526857 on d08dd83e0 and 52289861137 on ebbb0ac5c were still running/pending when I stopped: CHECK THEM. Sena3 sync tests not run locally.
- After the cache fix the 20k probe gave rename part of speech 22.9 s, semantic domain 48.8 s: no gain. Deleting a domain costs 50 s on the parent too, so the time is probably in writing 8,000 changed senses (snapshots, rows, search table); not profiled.
- App: FwLiteWeb on a generated CRDT project (analytics off, CI=true): 4 words load, complex form shows component "pear renamed (moved meaning)" under the sense's new entry. Screenshot in scratchpad pw/3-complex-form.png.
- Devin: PR 17 at 6792d8b (first job errored "inference unavailable", retry completed): 4 severe + 1, none tested by me. PR 281 at d08dd83e0: 2 severe, one fixed, one known limit. ebbb0ac5c has no Devin review.

## Open
1. Devin on Harmony, untested: late commit gives a parent's id to another type -> parent row deleted while children point at it -> commit fails (needs one id for two types); deletes of entities that reference each other may differ from before this PR (no such pair in LexBox); reaction moved to a type with the same short name not noticed.
2. Rename of a list item used by thousands of senses: 23-49 s at 20k, on every device and on every replay of that commit after a late commit. Profile the projection of changed senses.
3. A restore that only clears DeletedAt (planned #143/#144) would bring back stale copies: reactions skip deleted holders. A restore must refresh copies.
4. Total-changes cap and Skip default: recommended, not built.
5. Old-server check in #267: recommended against; release order server first.
6. No planted bugs at the lexbox level; no /code-review.
7. Duplicate link by a device that didn't know of a move defeats a delete of the first link by id (Devin, known limit, only an old FwHeadless writes it).
