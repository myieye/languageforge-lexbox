# read391: written BEFORE reading #391's code, tests or notes (19:32 UTC)
Setup: synced state S. A = word that goes, B = word that stays. L = what Lite typed since S. F = what FieldWorks did since S.
Control C = liblcm's MergeObject(A into B, lose nothing) run on a FieldWorks project that already had L.
Plain = delete of A wins, L on A gone.
## Wanted
| # | F | L | wanted |
|1| merge A>B | A.note typed, B.note empty | B.note = L (C) |
|2| merge A>B | A.note typed, B.note filled | both, once (C) |
|3| merge A>B | A.note changed old>new, both had text; FW joined "b a" | "b new", never old+new |
|4| merge A>B | A.note cleared | nothing added |
|5| merge A>B | nothing | no change at all |
|6| merge A>B | meaning's gloss of moved meaning | normal edit follows the meaning, not twice |
|7| merge A>B | new meaning added to A | meaning on B (or existing rule) |
|8| merge A>B, then B.note deleted on purpose | A.note typed | L ok; A's old text must not return |
|9| merge A>B then B edited after | A typed | B's FW text kept + L |
|10| merge A>B>C | A typed | on C once |
|11| merge A>B, X>B | A, X typed | both on B once |
|12| merge A>B, B deleted | A typed | nothing, no crash |
|13| sync again twice | | nothing changes |
|14| typed same text as B already has | | not twice |
|15| Lite typed in A AND in B | | both |
|16| L deletes A or B | | Lite's delete stands / existing rule |
## Not merges: wanted = exactly plain
|N1| A deleted, no more | N2 A deleted, B got similar text by hand | N3 A's only meaning moved to B, then A deleted (indistinguishable from merge by guid when B unchanged!) | N4 one of two meanings moved, A deleted with other | N5 copy A's text to B by hand and delete A | N6 A deleted, new word C with same form | N7 meaning moved to NEW entry (Move Sense to New Entry), A deleted | N8 A without meanings merged (no guid evidence): plain | N9 meanings of A split over B and C, A deleted | N10 example dragged to B, A deleted | N11 variant/complex form links to A repointed by hand
Danger scale for N3: text typed in A shows up on B, where the meaning went. Harm: user visible extra text, small. For N2/N5 worse.
## Risks
R1 false merge. R2 double text now. R3 double at later sync (text goes to CRDT, FW gets it, snapshot from CRDT). R4 kill between CRDT write and fwdata save/snapshot: repeat adds again. R5 text cleared on purpose returns. R6 A's OLD text (that merge joined or lost) treated as typed. R7 writing systems not in FW/ audio (pictures). R8 rich text spans/ws. R9 chain. R10 setting later turned on: double with merge change. R11 dry run differs. R12 the undo of a Lite edit. R13 homograph same-form. R14 non-text fields (MorphType, publish-in, complex form types, components). R15 performance: reads all entries.
## Six bugs to plant (names of behaviours, before reading tests)
P1 merge evidence loosened (any one moved meaning is enough / skip text check). P2 typed compared with nothing (all A's texts count as typed). P3 no check that B already holds the text. P4 chain stops at first step. P5 cleared text counted. P6 runs too when setting is on (double).
Six plants, chosen after the code, before the tests (19:40): P1 FieldWorks's own move of an item no longer wins in Follow. P2 `kept` empty. P3 no "would be deleted there" check. P4 KeepFirstTexts without citation forms. P5 all domains of source, not only new ones. P6 no Take(target) when the target is new since the snapshot. 
19:55 table (Read391Table.cs, lab): 15 kinds of true merges and 19 of not-merges x 18 Lite edits x 4 text shapes = 2448, control = MergeObject in FieldWorks with Lite's edits. Before/with #391 differs from the control: 614 -> 281 of 1080 (rest: FieldWorks edited too, or known), worse only where FW emptied the text after the merge (13). N1-N10: only N6 (merge by hand incl. allomorph) differs from plain = wanted.
Doubled word: FW adds words after the joined text, Lite extended A's old text -> "own old fw; old more". Fix planned in FindPlace.
N11-N19: differs in N13 (example dragged, gloss joined by hand, meaning deleted = merge by hand), N14 (homographs, all meanings moved), N16 (B already had A's headword as allomorph; one meaning moved, word deleted with the rest: 21 of 72, the only real false one). Doubled words nowhere in N.
20:07 harness rebuilt (/tmp/run/r391h, own builds of released/mid/lab). History 13: the second sync deletes exactly 2 links, w7->n(g7a) with n->w7, and w1->n(g5a) with n->w1: loops. History 1: w5->w4(g4b) with w4->w5. So the known link loop, both.
State "FieldWorks saved, snapshot not": since #180 the snapshot is recorded (Start, beforeSave) before the save, and PublishAndFinish runs before GetProjectSnapshot in the next sync; every exit either keeps the record, or drops it when hg and file lack the merge. Without #180 (develop, so the PR's own base) a failed Send/Receive after the sync, or a kill between Save and RegenerateProjectSnapshot, is enough.
20:14 plants: P1 P2 P3 caught; P4 (KeepFirstTexts of citation forms), P5 (old domain comes back), P6 not. Tests added for P4, P5; P6 makes no visible difference.
Seed 11 history 4: the same history loses the same meaning without #391 (switch 99) too. So it isn't #391's.
20:26 killed after saving FieldWorks, before the snapshot: all 1080 merges the same result. Text-only version loses 100, whole 16, without 282.
20:44 done: branch b260d8035, lab 37ad12b3f, CI 52836035281 (not read), OrderOfWritesTests 20 green on the lab.
