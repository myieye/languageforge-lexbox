# Notes: dynamic (Harmony emitted changes and reactions)

## What could break (written before any change, 2026-12-28)
1. Arrival order: two clients, same commits in different order -> same snapshots and rows?
2. Late commit stops an emitted edit / an emitted create: rows left behind, edits without a target (wedged sync).
3. Incremental vs RegenerateSnapshots, also with PR 14's batched rebuild and its reference index (staged snapshots of a dropped cascade must not stay in the index).
4. Reactions that trigger reactions; loops: depth is capped (64), width is not.
5. Deletes: nested removals now run breadth first, main ran depth first -> old databases and fresh replays differ (Devin severe, upstream review point 3).
6. Undelete: `before` is not null but deleted; copies made stale while deleted.
7. Emitted ids: an emitted create must derive its id from stored data; random id = different on each device. Id taken by another type (Devin severe).
8. Model versions: a reaction added with a version that lists the wrong type leaves state stale (upstream review point 4). An emitted change has no version of its own.
9. Older app without the reaction: applies the authored change only; what does it see, and is it right after the update?
10. Same commit synced twice: reaction must not run twice.
11. Bulk import: reactions run on every change; a reference lookup per change scans all snapshots without PR 14.
12. Foreign keys: row of an entity that is no longer created while another row points at it.
13. PR 16's "skipped change" memory must cover a cascade that is dropped, and only once.
14. Emitted changes under a commit of a newer app: a throwing reaction drops the authored edit too.

## State
- Harmony: branch `claude/dynamic-changes` (c1c0c68), fork PR 17, draft, base `claude/keep-unreadable-changes` (#16; holds #13, #14, #15, #4). Worktree /home/user/wt/dynamic-harmony.
- Lexbox: branch `claude/dynamic-changes` (f266cd924), fork PR 281, draft, base `claude/keep-unreadable-changes` (#267, on #257), with #217 merged in. Worktree /home/user/wt/dynamic-lexbox. `backend/harmony` is byte-identical to the Harmony branch; script /tmp/run/dynwork/synch.sh copies it and stages it (commit it alone).
- the maintainer's branches untouched. #154, #168, #224, #255, #256, #257 untouched.

## What an emitted change and a reaction can do (paths in harmony src/SIL.Harmony)
- **Emit:** `context.Emit(change)` in ApplyChange or NewEntity (Changes/EmittingChangeContext.cs). Never stored, no `$type`, not listed in a model version. Every client derives it again.
- **Reaction:** `config.Reactions.On<T>(name, order, (before, after, context) => ...)` (Config/ReactionBuilder.cs:66). Runs after EVERY change of a T, dynamic ones too: create (`before` null), edit, delete, revive (`before` not null but deleted). It may only emit. Never modify before/after: they are the live objects.
- **Order** (SnapshotWorker.ApplyCascade, SnapshotWorker.cs:141): the authored change; then a queue, first in first out: what the change emitted, then the delete cascade's removals, then what reactions emit by `order`. The whole cascade runs before the next change of the same commit. Nested removals jump the queue (ChangeContext.cs:77).
  - Useful for merging: emit the re-points BEFORE setting DeletedAt takes effect, i.e. in the same ApplyChange. They run before the removals, and a removal is skipped when the reference is already gone (SnapshotWorker.cs:205). So "repoint everything, then delete" in one authored change keeps what pointed at the merged word.
- **Reads:** GetCurrent<T> (null for another type now), GetSnapshot, IsObjectDeleted, GetObjectsReferencing, GetObjectsOfType (sorted by id). They see the state in the middle of the cascade.
- **Staged:** the cascade is kept or dropped as a whole. A throw fails the commit; under a change of a NEWER model version the authored change is skipped with everything, and remembered (#16).

## What they can't do
- No limit on width, only depth 64 (HarmonyConfig.MaxCascadeDepth). Authoring deeper throws, replay drops the rest.
- An emitted edit of an entity that never existed is silently skipped (SnapshotWorker.cs:194). An emitted edit of a DELETED entity is applied: check first.
- An emitted create needs an id derived from stored ids, never Guid.NewGuid(). A late commit can stop it; later authored edits then fail every sync unless `MissingEntityHandling.Skip` is set, on every client. Prefer edits in place. LexBox has no emitted create today, so it stays on Throw.
- They don't see `AuthoredModelVersion` or whether they run live or in a replay. For "ignore a delete by an app older than merging" the context would need it: ChangeContext is made in ApplyCascade, where commitChange is known one level up (SnapshotWorker.cs:121). Small addition, not made.
- A reaction doesn't give a copy its first value: the change that sets the reference must read current state.
- The holder must list the source in GetReferences, or the reaction can't find it.

## Model versions
- Adding, removing, reordering a reaction: new model version, it may be empty. The upgrade then rebuilds ALL snapshots (ModelVersionService.cs:44-57). At the same version it throws on opening.
- Changing a reaction's code: give it a new name (`x-v2`) plus a new version, otherwise nothing notices.
- A change type that starts to emit: list it with invalidateFrom: 0.
- LexBox: 0-2 released, 3 = #257's rebuild, **4 = this branch**. Links, custom fields, reversal, merging and hierarchies move to 5 and up. If links ship together with this, put them in 4 while it is unreleased.
- Every release that adds a reaction costs everybody one rebuild. So ship reactions for links, variants, merging and homograph numbers together.

## An app without the reaction
- Applies the authored change, keeps the old copy or link, reports nothing: `FindSkippedChange` returns null. So #267 does NOT protect FieldWorks from an old FwHeadless. Update FwHeadless first.
- After its update the rebuild gives it what everybody has (test AnAppThatGetsTheReactionsWithAnUpdateCatchesUp).
- What it authors meanwhile is replayed with the reaction: old fix-ups ("add new link, delete old link") must be harmless. For links they are, see below.

## LexBox links as they are now
- Reactions: LcmCrdt/Changes/Dynamic/CopiedDataReactions.cs. `component-entry-of-moved-sense` emits RefreshComplexFormComponentChange, which edits ComponentEntryId in place and sets `ComplexFormComponent.FollowedSense` (internal, JSON only, no column).
- AddEntryComponentChange: goes to the sense's current entry; a duplicate that has FollowedSense is replaced (emits its delete), any other duplicate makes the new link deleted as before.
- EntrySync: component links to a sense are matched by (complex form, sense); ComplexForms.Remove skips a link whose sense merely left the entry.
- This does what #154's and #168's "Move...WithSense" types and the repair step were for. #154's "removals before adds" in EntrySync touches the same lines and is still useful for loops.
- Limits: "add new link, move sense, delete old link" loses the link (nobody writes that order). A link whose authored entry is deleted before it stays deleted although its sense lives on: for "a link made offline survives a merge" change `shouldBeDeleted` in AddEntryComponentChange to look at the sense's entry. Free until version 4 is released, but it brings old dead links to life, which then go to FieldWorks.

## Homograph numbers
- "All words with the same headword" isn't a reference, so GetObjectsReferencing can't find them, and GetObjectsOfType<Entry> loads every word for each change: far too slow for an import. Needs a lookup by key in the view (SnapshotIndex in Db/SnapshotView.cs is the place), a Harmony addition.
- A number set by FieldWorks must be an authored change the reaction respects.

## Measured (Harmony sample, 20,000 words, one run, busy machine)
Import with/without reaction: no slower. 2,000 renames in one sync: 7.6 s before the index, 1.4 s after, 0.5-0.9 s without reaction. Full rebuild 2.3-2.8 s both.

## Clashes with the fork's Harmony PRs
In substance: #4 (row of an entity without snapshot: kept there, removed here), #14 (index must include the cascade in progress), #16 (skips whole cascades; blind to missing reactions). Only text: #8 in AGENTS.md. None: #2, #3, #13, #15.

## Test results and what is open
- Harmony suite local: 742 total, 0 failed, 3 skipped (known). CI on the lexbox copy green. Lexbox CI run 52272820443 (f266cd92): .NET, API, viewer unit tests green, and the viewer UI tests too.
- Tests for replay: harmony DynamicChanges/DynamicReplayTests.cs, lexbox LcmCrdt.Tests/Changes/CopiedDataReplayTests.cs (random histories on 4 devices; add your links and merges to RandomChange), CopiedDataTests.cs (tables of link histories), FwLiteProjectSync SyncTests.MovingASenseTakes...
- When a test sends the same Commit objects to two clients, copy them through JSON first: a commit object carries the snapshots of the client it was saved by.
- Open: no independent review, no Devin run on 17 or 281; upstream's two design questions (Skip as default, a width limit); #89's homograph tests not looked at; speed on a real FW Lite project not measured.
