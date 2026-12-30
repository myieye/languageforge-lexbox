# latereview (started 15:16) — PR 385 review
## My own risk list, before reading the PR's code/tests/description
Who deleted
 1 author name "FieldWorks" check: person named FieldWorks? old commits without AuthorName (before stamp existed)? commit metadata after restart comes from db: ok if stored. FwHeadless' other commits (repairs, imports, media) stamped too.
 2 the delete that hit the part is the MOVE commit (person's) when move is newer than delete; the FW cascade commit when older. Both must be handled. Deciding on part.DeletedAt==commit time alone wrong.
 3 parent deleted by both: FW deletes W2, Lite deletes W2 too (before/after): whose delete counts? Harmony keeps first by time. Move by A into W2 then B deletes W2 on purpose (B saw it? late B didn't).
 4 part deleted ITSELF in Lite after (or before) the move: must stay deleted. After: part already deleted by cascade -> DeleteChange on deleted object = no new snapshot? reason lost -> revived. (UI: the user of late device deletes S1 in W2, offline, after moving). KEY.
 5 part deleted by deleting its OLD parent / new parent in Lite; grandparent: example moved to sense S2 in W2, FW deletes W2 (cascade S2). parent's delete is a cascade.
 6 Lite deletes W2 on device B (person), while FW deletes too in same merge -> person's delete first. Part moved in is then deleted by a person in an equal way = develop's rule.
 7 chains: S1 W1->W2(deleted by FW)->W3 (alive): the sense stays DeletedAt after move to W3 (develop bug-ish). Revived at W1 rather than W3? or W1->W3->W2. Then old place vs. Lite's last living place.
 8 old place also gone: FW deletes S1 itself/ W1: must not come back (FW doesn't have it).
 9 FW moved S1 elsewhere since; revived where FW has it. fine.
Content
 10 edits made in Lite to the part before/after the move (gloss) - revive with FW's/old text loses the Lite edit. And edits by later commit.
 11 snapshot removal => create of whole sense incl. examples, pictures (pictures in Sense at develop? json), translations; examples of S1 were cascade-deleted too: recreated? example moved out of S1 earlier by Lite to a living sense: would be taken over/moved back (the create payload includes X though alive elsewhere). Example deleted on purpose in S1 by Lite comes back!
 12 component links to the sense (ComponentSenseId): cascade deletes link rows; snapshot has entry.Components with the sense; first diff no change -> CRDT lacks -> FW link deleted.  Complex form links of revived part must be re-added.
 13 parts of speech deleted meanwhile; semantic domains; order/position on both sides.
Harmony
 14 CreateChange with existing id revives in replay; if a yet later commit older than create arrives fine; delete by person older than the create but arriving later (B's delete of S1 with time < create): create after delete revives it — B's intended delete lost. Later time: deletes ok.
 15 create's timestamp vs the late move's timestamp: device clock ahead => move is after create => move applied to living sense, EntryId = deleted W2 -> deleted again! Hybrid clock: FwHeadless has received the move, so create is later. But another later-arriving move (device B, stamped later) → again next sync. fine, settles.
 16 replay order: Create in W1 requires W1 not deleted.
 17 older apps: CreateSenseChange is known everywhere. Good.
Sync
 18 dry run works on copy; must not write the real one. SyncMissingTranslationIds.
 19 abandoned merge (S/R fails after): CRDT already holds created S1; snapshot old -> next sync: S1 is alive so not late: snapshot S1 in W1, CRDT W1. ok
 20 second sync: 0/0. ParentsDeleted still in history: S1 alive now.
 21 speed: load all commits/snapshots for every sync? must filter to missing ids in snapshot.
 22 sense missing from Lite but in FW & snapshot in the ordinary case of people deleting: must be cheap and right.
 23 snapshot missing item that Lite deleted... "taking out of snapshot" when FW ALSO changed it -> create with FW's.
 24 word merges in FW (S moved from W2 to W1, W2 deleted) vs Lite moving into W2: merge follow (#288).
 25 device sync mid-way: A's move arrives in 2nd SyncHarmonyProject after snapshot regenerate: exactly the late case; snapshot from CRDT before.
- 15:45 table harness: /home/user/wt/lr-dev (branch lr-late-work, uncommitted) ZzLateTableTests.cs, /tmp/run/lr/{run.sh,cmp.py,rem.py}. LR_FIX=0 = develop.
- FOUND (confirmed in table): (1) link C->S1 (component with sense) lost when S1 is rescued; (2) chains: moved into deleted then on to living / back = still lost both sides; (3) example deleted on purpose in rescued sense comes back (documented). Limits: new example/edits in Lite in rescued sense lost; old home deleted in Lite too -> lost as develop.
- Plan: rewrite Find purely from changes: lost iff no person's delete of it, or of anything it was in before it left. + links out of snapshot + purposely deleted examples out of FW list for 1st diff.
- REPLAY mismatch on develop = Harmony #4 (known)
- 16:15 rewrite done in lr-dev (uncommitted): MovedIntoDeleted.Find by history of changes; LateMoves.Restore creates again in CRDT as of last snapshot BEFORE the diffs (keeps FW's edits via normal diff). Table 2400 random: links + chains + purposely deleted examples fixed. Next: 1xFW × 3xB sample, tests, plants, perf, lab, Devin
- 16:30 pushed 80b6810dac086827650f32310aa3dc99c4ffa77b on claude/moved-into-deleted-late. Zz tests kept in /tmp/run/lr/zz. Next Devin, CI check, body, lab merge (/home/user/wt/lr-lab)
- 17:15 done: #385 at 7a89d82c9, lab-late-on-batch26 14da085f1, CI 52791079047 (pending), body updated. Table code /tmp/run/lr/zz, results /tmp/run/lr/*.tsv
