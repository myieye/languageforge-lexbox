# linksreview notes (started 14:01 UTC, Dec 28)
Worktree /home/user/wt/linksreview (branch claude/variants-dynamic)

## Risk list, written before tests/notes/commit messages
R1 Old history replay loses/doubles links (version split, FollowedSenseFrom). Old sync = add(new entry)+delete(old id).
R2 Replaced link emits a delete: the other device's edits/ids; only `ComponentEntryId` equal to FollowedSenseFrom blocks. Move A->B->A, A->B->C.
R3 ReferenceEquals(c.Change,this).Single throws if a change object is copied (history view, dry run, previews, bulk import) or emitted (merging).
R4 Sense moved INTO the complex form/variant itself: FW keeps self link; CRDT add drops it as loop => next sync deletes it in FieldWorks. Components are not filtered on the FW side (ToComplexFormComponents), variants are.
R5 FW merge: sense moved then entry deleted; offline add/ reorder / delete of link; cascade order.
R6 EntrySync link matching: sense owners from "after"; second diff; removes before adds; sense deleted meanwhile; link's other end deleted; half-finished sync; snapshot with doubled link.
R7 Two targets in one variant ref: split on edit, delete one, types/comment both; second ref to same target.
R8 WithVariantsAddedOnBothSides ToDictionary throws on repeated Ends => sync stuck for ever.
R9 FindComplexFormComponent/FindVariant SingleOrDefault throws with two links to one sense => sync stuck.
R10 History query inner join: hides cascade deletes from an entry's/sense's history. Was that wanted?
R11 Loop rule must be order independent of components vs variants, old app doesn't know variants.
R12 Old app next to new: it applies moves without following; its FwHeadless re-adds; upgrade.
R13 UI: which entries are refreshed after a sync when links follow a move.
R14 Formats: names, JSON, unknown future fields, patches (OnlyChanges), VariantTypeRef object, ends identity.
R15 FK/migration: NoAction, existing rows with orphan.
R16 variant types: deleted/unknown/protected, inflection types, subtypes, standard types duplicates.
R17 reactions: missing guard makes endless emits, or a delete resurrects a link.
R18 LinksModelVersion constant drifts from the version number.

## Findings
F1 (R4, REAL): a FieldWorks component to a sense that sits in the complex form itself is refused by the CRDT as a loop; the next sync deletes it in FieldWorks (also right after import). A NEW FieldWorks entry holding one stops the sync (EntryValidator), and in Lite such an entry can't be saved any more. Fix: hide on both sides, as variants do.
Own test: FwLiteProjectSync.Tests/LinkHistoriesTests.cs (random three-way oracle: components+variants+FW merges+two-target refs; LINK_HISTORY_SEEDS=a-b). Seeds 1-6 green.
Two-target ref: two links, ref untouched by sync rounds (test AVariantRefWithTwoComponents...).
Format: Harmony Change has JsonExtensionData, so a new field in a change survives an old app.
F2: WithVariantsAddedOnBothSides asks GetEntriesByIds for every variant word: more than 32,766 -> "too many SQL variables", sync can't run. Chunk in repo (scratchpad/chunk.py), test in BasicApiTestsBase.
Fixed for F1: production in both wt/linksreview (variants) and wt/linksreview-l (links); not committed yet. Two-version harness: /tmp/run/keep/LinksTwoVersions.cs + links-two-versions.sh (never commit).
Screens: wt/linksreview-s, claude/variants-dynamic-screens, #177 merges without conflict.
F2 REJECTED: 33,000 ids pass (tested). Nothing changed.
F3: found while planting bugs: "old link lives though the entry it names is deleted" was noticed by no test. Added ALinkThatNamesADeletedEntry_StaysDead..., and the random old histories now also check that nothing dead comes back.
F4 (small, was in variants already): a link deleted in FieldWorks while Lite hides it (sense moved into the linking entry) came back. Find* now also finds hidden links. Test ALinkDeletedInFieldWorksWhileLiteHidesIt.
Two versions (#267 beside this), 60 random histories x 6 exchanges + upgrade, users' loop rule applied: 0 diverged (incremental = upgraded = fresh), 0 lost, 4 with an extra link that the old app refuses (loop through a meaning). Without the users' rule: 12 of 60 lose links = only with loops nobody can add.
Seed 328: accept.
Restore (#143/#144) is not on this stack. Moving a meaning to another word has no screen.
App tried 14:52-15:00 (analytics off): add variant of word and of meaning, meaning moved elsewhere (from outside; no screen moves one), into the linking word (hidden, still saveable), out; deleted main word; Activity + history. All right. Pre-existing: /activity/authors fails when a commit has a name but no id beside template commits (only my artificial commit).
Commits: links b5b60f850, variants addff7a8d, screens 65cd546d8 (local until pushed). Next: seeds 1-420 result into OldLinkHistoryTests comment, push, PRs (stack 281,links,variants,screens), CI by hand, Devin.
PRs 283 (links) 284 (variants) 285 (screens), stack 286 on 281. Bodies in scratchpad body-*.md (placeholders OLDSEEDS, DEVIN to fill).
15:15 pushed c488a5573 / f60f4a393 / 872ed9154, CI dispatched, Devin launched on 283-285. Uncommitted in -l: comment in OldLinkHistoryTests (seeds 188/395 keep a link that is right to keep). Commit it with Devin fixes.
Devin: 283 severe (delete + move into itself in one interval: link comes back when it moves out) = true, kept as limit (never loses). 284 a (edits in FieldWorks to a link Lite hides are overwritten) = REAL, fixed in CrdtVariantApi.SubmitCreateVariant + test ALinkEditedInFieldWorksWhileLiteHidesIt; 284 b (delete+recreate in Lite restores old types/comment) = true, deliberate (#168), limit. 285 (ProjectSaveQueue gives up waiting after 30 s, then disposes services) = belongs to #133, not looked into.
Fork API red once on variants: two test classes of #267/#257 create liblcm projects in parallel (Dictionary race in CmObjectSurrogate.SetClassName). Not from here.
15:3x pushed a521afd35/d8b477c52/cd940bc7c, CI dispatched; bodies updated. Left: check CI green, final report.
DONE 16:05: #283 a521afd35, #284 d8b477c52, #285 cd940bc7c all green. Verdict: ready to build merging on.
For merging: AddEntryComponentChange finds its version with ChangeEntities.Single(ReferenceEquals) -> throws when emitted. RefreshX reactions skip deleted links. Hidden links (own sense) are in the tables, not in the api.
Planted bugs: /tmp/run/keep/linksreview-mut.{py,txt}.
