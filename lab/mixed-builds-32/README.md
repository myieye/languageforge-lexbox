# Released, middle and new builds beside each other, on batch thirty-two (lab, never merge)

December 31, 2026. Example data only. The method is that of claude/lab-old-beside-new.

| Name | Commit | What |
| --- | --- | --- |
| rel | e0dd571c7 | develop at the December 1 release |
| mid | 38505400b | release 1, claude/lab-groundwork-together |
| new | f51d7bef5 | claude/lab-reader32-lane2 |

The server is new (documented order). `SRV=new+` turns on `RepeatFieldWorksMergesInCrdt`.

- `scen.py`, `scen2.py`: named histories with what each person expects, checked on every device, in the raw FieldWorks file, against a new download and against a full replay.
- `randomly.py`: 60 random steps each: edits on 5 devices, FieldWorks edits, updates in place, and at the end every typed text and every restore is looked for.
- `scen3.py`: what liblcm alone does when a meaning goes to another word.
- `noop.py`: which of the restores that `randomly.py` names had nothing to restore on their device.

Two traps in this kind of harness: devices copied from one download share a client id, and then miss changes; and moving a meaning with `SensesOS.Add` leaves it in the list twice, or its grammatical info in the old word.
