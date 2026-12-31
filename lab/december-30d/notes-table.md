# The rest of the table: every edit in FieldWorks times every edit in FW Lite, on one word (December 31, 00:13 to 02:00 UTC)

Build: claude/lab-batch29 at cf71a9d75, which has #385 at 31e799e71. Real Send/Receive. Together with notes-385.md every timing has now run in full, except that the two late timings cover the pairs with a move, delete or merge.
Changes to the check are on claude/lab-table-on-batch29. The main runs used its first commit (2c4d245b5, same judge as before), the extra controls and the "swap" runs the second (f2de6b24e).

## What ran
| Timing | Pairs | With a finding | Explained by |
|---|---|---|---|
| WhileAMergeWaits | all, about 2,420 | 407 | two FieldWorks users get the same in 395; the other 12 below |
| AfterTheSync | all | 404 | the same in 383; the other 21 below |
| AfterAnotherFlexUser | all, each with a third edit | 163 | no control; read by kind: a delete wins, a merge moves things, or the order (below) |
| AfterARolledBackMerge | quarters 2 to 4 | 307 | as WhileAMergeWaits or the control in 305; the other 2 are "random id" below |
| AfterARolledBackCommit | quarters 2 to 4 | 92 | as BeforeTheSync or AfterARestart in all 92 |
| FwLiteDuringTheSync, FwLiteWhileAMergeWaits | those with a move to another parent, delete or merge | 98 each | the same as on 384cf7c9d, pair by pair |
| OnlyFlexXFirst, OnlyFlexXSecond (control) | all | 431 each | |

In none: a failed sync, sides that differ, a new device or a replay that differs, a sync that doesn't settle, or something gone that nobody deleted. BeforeTheSync ran again for quarters 2 to 4, as the control of the rollback.

## By cause
1. **Chorus doubles what one moves or merges and the other edits.** By far the most. For "FW Lite moves a meaning to another word" the control now has the same move by a FieldWorks user, made with liblcm (FieldWorks has no command for it): it doubles in the same pairs.
2. **Which copy keeps its id is random, for a meaning that FieldWorks moves to a new word.** The new word gets a random id. In six more control runs, the same pair of FieldWorks edits gave now one, now the other, about one time in ten; it is probably about which of the ten files the word lands in (not proven). Seen in 17 kinds of edits. This explains what is left of these pairs.
3. **A meaning that comes back has no part of speech.** Chorus, also with two FieldWorks users.
4. **A part of speech changed in FW Lite while FieldWorks gives another meaning of the word the one it had.** That other meaning then has FW Lite's new one. Two FieldWorks users who choose it in the meaning lose it there instead (empty). Two who change it under "Grammatical Info. Details", in place as our sync does, get what we get. The sync does it in place so that analyses of texts keep it. Only when Chorus merges the two.
5. **FW Lite deletes a meaning with subsenses that FieldWorks edits or moves: they come twice.** The control had FieldWorks' own delete, which takes the subsenses along. With a FieldWorks user who keeps them as the sync does, the outcome is the same. 5 (waits) and 9 (after) pairs still counted as different because FW Lite's word keeps the id of the deleted parent. The judge handles that now.
6. **Shared picture replaced in FW Lite.** The sync gives that picture its own file object, so other words keep theirs, and the meaning counts as edited. With a control that does the same: the same.
7. **Recording of an example replaced, meaning or example moved.** Doubled as in 1. The copy still plays the old recording; with two FieldWorks users its file is gone. 3 pairs in each.
8. **Deleting wins.** What is added to a deleted word or meaning is gone in the timings that the sync decides. Known decision for Tim, seen again: FieldWorks moves a meaning to a new word and FW Lite deletes the old word. The meaning is gone and an empty word stays. With two FieldWorks users it stays.
9. **Merges and late edits:** a recording or text added to a word that the other side merged before it arrives is on neither side (known limit, merging only). A meaning put first late lands before those of the word it was merged into.

No fault of ours was found that isn't known or decided, so nothing was fixed in the product, and nothing was added to a list of known failures.

## The unexpected order of subsenses is no fault
Smallest case: S0, S1 with subsenses S1a and S1b, S2. FieldWorks swaps S1a and S1b, FW Lite moves S0 last.
Two FieldWorks users get S1 S1b S1a S2 S0, and so do we. Both changes are there. The judge compared FW Lite's flat list with each person's whole list, and called that neither one's order.
The same holds for S2 first, for a subsense moved to another meaning, and for a meaning made a subsense.
One differs, for a subsense made the last meaning while FW Lite moves S2 first: we get S2 S0 S1 S1b S1a, which is what both asked for; Chorus puts S1a behind S2, at the front.
With S0 moved last instead, both want the last place: S0 S1a with the sync, S1a S0 with Chorus.
The judge now compares siblings, with a test for these cases (WordJudgeTests). Swapped subsenses have moved to the pairs that may have no finding at all. Beside every edit that takes nothing away they have none, in BeforeTheSync, DuringTheSync, WhileAMergeWaits, AfterTheSync, AfterAnotherFlexUser and FwLiteDuringTheSync.

## How to run it again
`table/`: `sim.sh` runs one part from a copy of the build output, `worker.sh` takes parts from a file `jobs`, `an.py A -- B` shows what A has and B doesn't, grouped by kind. Needs `bin/python3` (3.12 or older) and `sim/<copy>` beside them.
Four at a time on 4 cores: 8 to 14 minutes for a quarter, no timeouts. Each run leaves `hg serve` processes behind: stop them.

## Not covered
AfterAnotherFlexUser has one third edit for each pair, not all. It has no control. The late timings without a move, delete or merge ran only on older builds. FieldWorks itself was never used, only liblcm and Chorus.
