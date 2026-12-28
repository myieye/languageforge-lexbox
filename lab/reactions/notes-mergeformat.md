# notes-mergeformat (last look at the stored merge format, PR 288 claude/merge-dynamic; then PR 293 upward)
Worktree /home/user/wt/mergeformat (local branch mergeformat-local, tracks claude/merge-dynamic). Started Dec 28 20:45 UTC at 1245c3e4d.

## My own risk list for the six review commits (written from the product code, before their tests)
Included
 R1 Included lists only what is merged DIRECTLY into the source; something merged into the source, undone, and merged again (or merged into it through a chain) may count wrongly.
 R2 For an entry merge the same Included goes to the emitted sense merges: an id known for one but not the other is hidden (known for source, unknown at sense).
 R3 The author knew a merge that late commits later turn into none: Included names something that isn't there. Must be harmless.
 R4 Included checked only on the source, not on the target: texts the author chose for the target were computed without what somebody merged into the target meanwhile -> their patch overwrites the joined text.
 R5 Sense in the source entry that has an unknown merge but isn't combined: merge should go on (its texts stay on that sense).
UndoMerge with IntoId
 R6 merge A>B, undo, merge A>B again by another device: late second undo of the first merge takes back the second one (same IntoId). R7 A>B undone, same time two merges. 
 R8 emitted undo with IntoId null of a sense that was merged by somebody else into something else.
 R9 a stored UndoMerge without intoId (null) by JSON must still load.
Dropped links
 R10 DroppedByMerge reset in the adapter's DeletedAt setter: order of set (DeletedAt then flag); cascade deletes reset it; the setter also runs on null? JSON load goes elsewhere?
 R11 a link repeated when added (no merge at all) gets DroppedByMerge; then the other link is deleted on purpose by a person -> stays gone? An undo of an unrelated merge revives it.
FieldWorks merge by the allomorph
 R12 a user moves all senses A>B, adds A's headword as an allomorph of B by hand and deletes A: that is a merge by hand. OK. But an allomorph that B had BEFORE the last sync says nothing. 
 R13 A deleted for good and one of its senses earlier moved to B; B happens to have the allomorph.
 R14 empty entries (no senses): never recognised.
 R15 what the CRDT added to the deleted entry (comments, senses) goes to the wrong word if the guess is wrong.
"snow" and "snow storm"
 R16 trailing match " "+text only when one other text is whole; entries with a single writing system are strict; a joined first writing system.
Allomorph spelled differently
 R17 an allomorph kept because only its Form text differs; audio alternatives; custom fields.

## Progress
- 21:05 UTC. Lab branch claude/lab-merge-texts-inside in the worktree (uncommitted): `Edits` (IChange[]) inside Merge: and UndoMerge:. Table of 18 cases both ways: /tmp/run/mf-table.txt (LcmCrdt.Tests/Merging/MergeTextsLab.cs). Random texts: /tmp/run/mf-texts.txt: inside 3 of 120 histories have a text of a word that isn't merged there; beside ~60+ of 120.
  Decision: inside wins. Beside, a merge that does nothing overwrites B's headword with A's (B's own text gone, or two words A). Inside loses only the choice, and the screens (#268) offer no free typing.
- Lab baseline at 1245c3e4d (270 histories with FieldWorks): /tmp/run/mf-base.txt, compare with /tmp/run/md-cmp-old.txt.
- Plan for the delete (task 4): a delete undoes the merges into the word that its author didn't know. The author names the known ones by deleting them in the same commit (no new type). Replaces keep-merged and AuthoredModelVersion.
- 21:25 UTC. Lab pushed (claude/lab-merge-texts-inside f97508e02). Winner (inside) + delete rule committed locally as 9f3e7de72 on mergeformat-local, not pushed until tests are green. Mutations running: /tmp/run/mf-mut.py -> mf-mut.txt in worktree mergeformat-mut.
- Allomorph rule table: /tmp/run/keep/mf-allo.txt (lab test AllomorphRuleLab.cs.txt beside it, NO_ALLO env in MergedEntries needed). Right in all real merges; with an allomorph that was there before, Lite's new meaning, note and comment go to that word instead of being deleted. Keep.
- Baseline lab at 1245c3e4d: 3 of 270 lose something (1001/8, 1041/8, 1111/0), all after a sync killed before the snapshot; compare with mf-diff.py.
- 21:35 UTC. NEW FAULT found by the text check in random histories: two people merge different words into the SAME one offline and both choose a text: the later text hid the other (27 of 120 random histories lacked a text of a merged word). Format change: `Included` now also names what is in the target (and in the senses combined into); the merge does nothing if the target has unknown merges AND the merge edits it. UndoMerge got `Included` too (its edits aren't applied to something that got another merge since). After: 0 of 120 lack a text (13 have one too many: author knew a merge that later turned into none; known limit).
- 21:56 UTC. Pushed eaec9ab71 to claude/merge-dynamic; CI run 52393276300. Also fixed: Postgres jsonb sorts the properties inside Edits, so `$type` isn't first there (EditsJsonConverter + CanReadAChangeAsTheServerReturnsIt).
- Final lab (build of 419724c49 without the converter): 3 of 270 lose something, end states byte for byte the same as at 1245c3e4d (/tmp/run/mf-new.txt).
- Throwaway merge with #180 for RandomMergeRecoveryTests: worktree mf-crash (never push). Mutations: /tmp/run/mf-mut.txt.
- PR text draft: /tmp/run/mf-body.md (placeholders @@..@@).
- 22:20 UTC. CI at eaec9ab71: .NET red only in Sena3SyncTests.LiveSena3Sync: sena-3-live.verified.sqlite stores the reaction names and the list of version 4 (script /tmp/run/mf-fixture.py patches both; the homograph branch's own copy needs the same after the merge).
- Changed again: a knowing delete is a type of its own, `DeleteWithMerged:Entry/Sense {EntityId, Included}` (6 stored types now), written only when something is merged into it. Naming the merged words as deletes in the same commit deleted a word that somebody had taken out of the merge meanwhile (test TheRemainingWordIsDeleted_AfterAnUndoThatSomebodyDoesntKnow).
- Two builds side by side (#267 against eaec9ab71 with texts): 12 seeds, 0 diverged (/tmp/run/keep/merge-two-versions.sh, LinksTwoVersions.edits.cs).
- Mutations so far: R1..R4b noticed; survived R1d (test MeaningsCombinedOneAfterTheOtherInFieldWorks added) and R4c (AWordWhoseFormTwoOthersHave added).
- Next: seq6 tests, commit, push, CI, mutations N*, crash test in mf-crash (merge final in), Devin, merge up (worktree mf-homo has the merge with eaec9ab71 uncommitted: redo).
- 23:13 UTC. claude/merge-dynamic at 3a70fba68 (pushed), CI run 52404624622 in progress; run 52401270192 at 072078a29: .NET green, UI red only in entries-list.test.ts:441 (WebKit), the test that also needed a retry on earlier heads.
- Devin at 7b0ab438b: 2 severe; D1 fixed in 072078a29, D2 (meaning of the deleted word combined into one of the other) left as known limit with a test.
- Final lab: 270 histories, 3 losses, byte for byte the same as at 1245c3e4d (/tmp/run/mf-final.txt).
- RandomMergeRecoveryTests with #180: seeds 4-11, 16 of 16 passed (worktree mf-crash, never push).
- Merge upward ready locally in mf-homo (f0124ce5e), tests /tmp/run/mf-homo2.out, then push to claude/homograph-dynamic and start CI there.
- PR text: /tmp/run/mf-body.md, fill @@HEAD@@ and @@CI@@.
- 23:30 UTC. PR 288 text and title published (publish again with: bash /tmp/run/mf-pub.sh "<CI sentence>"). CI 52404624622 at 3a70fba68: UI job attempt 2 running (entries-list.test.ts:441 WebKit, also red on #293 at f7ced7f0d before this work).
- claude/homograph-dynamic: the homograph reviewer merged 3a70fba68 up itself (aa50ebe2f). I pushed nothing there. I overwrote #293's description once by mistake and restored it from hr-293.md.
- Outdated: "Why" in the description of Harmony fork PR 18 still says the remaining word comes back.
## END STATE (Dec 28, 23:56 UTC)
- claude/merge-dynamic 3a70fba68, CI green (UI on attempt 2). claude/homograph-dynamic aa50ebe2f has it, CI green. PR 288 description and record final.
- Format final: yes, with the reservation that no second agent has read Edits, the wider Included and DeleteWithMerged.
- Worktree mergeformat kept; mf-* worktrees removed.
