### Proposed for the list, not judged yet

The count is behind the replay. Each was looked at in the raw files of both commits. None loses anything that a user entered.

- **FLEx added or deleted a complex form reference that says nothing.** It has no type, component or comment, so FwLite doesn't show it, and sync leaves it. The entry is in both commits. Known kind.
  - `NotApplied`, `LexEntryRef.(deleted)`: fd0370e20c45 (1), e672cfa8db3f (1), cb65fd4e63a9 (1), 68247cf94b24 (1), d53ec8d70cc1 (1)
  - `NotApplied`, `LexEntryRef.(created)`: 25bfade147cb (2), 8cb3a3e2f8c0 (2)
- **FLEx deleted a complex form reference that had a type and no components.** Sync takes out the type and leaves the empty reference, as liblcm does. The entry is in both commits. Known kind.
  - `NotApplied`, `LexEntryRef.(deleted)`: ddab6594f395 (1), 66d4ece1d2ad (1), 5624239f198a (1), ad3472e8d25c (1)
- **FLEx left a homograph number on a word without a headword.** Both commits have no text and no citation form in the writing system that FLEx numbers by, only in others. The number went from 0 to 1 or 3, and nothing else in the entry changed. Control with liblcm alone: typing a headword there and taking it out again leaves exactly this number, and liblcm's own correction makes it 0, as sync does. Known kind.
  - `DiffersFromImport`, `Entries.HomographNumber`: f188666e6051 (1), a26ee69f958b (1)
  - `Echo`, `Forward, FLEx files`: f188666e6051 (1), a26ee69f958b (1)
  - `Damaged`, `LexEntry.HomographNumber`: f188666e6051 (1), a26ee69f958b (1)
- **New variant: FLEx left the numbers 0 and 2 on two homographs.** They had 1 and 2 in the older commit, with the same headword and morph type. FLEx shows no number for 0. Sync makes them 1 and 2 again, which is what liblcm's own correction does alone with this commit (control). The list has the same with twice 0.
  - `DiffersFromImport`, `Entries.HomographNumber`: e861825e69ec (1)
  - `Echo`, `Forward, FLEx files`: e861825e69ec (1)
  - `Damaged`, `LexEntry.HomographNumber`: e861825e69ec (1)
- **FLEx chose another default font for a writing system.** In each file the default font is another one. Sync adds the new one, and the old one stays marked as the default. Known kind.
  - `WrongValue`, `(writing system file).special/external-resources`: 5098742b99d4 (1), 25bfade147cb (3), 8cb3a3e2f8c0 (3), d865cc282407 (3), 1022298e07e8 (1), a0e549c71d8e (1), 09b0f242c1e5 (2), 80e262c447e8 (1)
- **New kind: FLEx gave a writing system its own sorting rules.** These only go from FLEx to FwLite, by design (`UpdateWritingSystemProxy`), and no FwLite user can edit them. FwLite gets them. On the way back, sync can't bring them to the older FLEx project, so it gives FwLite the state of that one again: the stored change takes `IcuCollationRules` out. The same as with reversal entries. 8cb3a3e2f8c0 is the merge that follows 25bfade147cb two minutes later and holds the same edits.
  - `Echo`, `Backward, jsonPatch:WritingSystem`: 25bfade147cb (1), 8cb3a3e2f8c0 (1)
