# Last attack on the stored formats (Dec 31, from 00:50 UTC)

## My own regret list (written before reading the verdict's attack section)

1. Reference beside links: variant links carry types/comment/hide, the reference carries them too = two copies. Old app edits one link's comment. Who wins?
2. "Links decide who is in the reference" would delete components that a link can't hold (loop in FieldWorks, repeats): refused link looks like a removed link.
3. Old app restores a deleted word (creates it again): `Details` gone? links get new ids, so a reference must not name links by id.
4. Old app merges two words: reference and Details of the merged word.
5. Entity ids are one space in Harmony: a second record with an id that a record of ours has (reference = id of its word; list item = part of speech id).
6. An old SERVER sees definitions/values it doesn't read in FieldWorks as deleted there, and deletes them from the project.
7. First sync after the upgrade: snapshot file has no numbers/references: "not known" must not read as "emptied".
8. Two indexes, one writing system: owner. Old app changes writing system / adds entry while a new one changes the index's.
9. Field ids in two schemes (normalization, case, type in the id).
10. Released names: `ReversalEntry`, `delete:ReversalEntry`, model versions.
11. Information dropped at the first sync when there's no .fwdata any more.
12. Old app stores an unknown PROPERTY in a known change: really kept by an old build when it passes it on?

## What was built (branch claude/lab-formats-door-open, never merge)

The trial's own code, shortened: `EntryReference`, `ReversalIndex`, `Allomorph` (class without an entity) with `Details.CustomFields`, `Details` on an entry,
`EditFieldsChange`, `CreateLcmEntityChange`; ours: number and list item values on a meaning. Model version 11, one migration. Two old devices = a real build
of 61408af01 in its own process (worktree /root/wt/old61408, not only an imitated database). The server is imitated (JSON with sorted properties, fails if a commit comes back changed).

## Outcome: NO stored change is needed now. "For free" is true of the data, not of the code

Per item of my list:

1. Two copies of a variant's comment/type/hide: solved by a rule (links win; a link that differs gets its own reference). FieldWorks sync does that already (EditVariantRef/MoveToOwnRef).
2. "Links decide" alone would have deleted loops that FieldWorks has. Rule: a component without a link counts if there never was one. Deleted links stay in the snapshots, so an app can tell.
3. Restored word: links get new ids, so references must name words, never link ids. `Details` survives the old app's restore.
4. Merge by an old app: `Details` stays on the merged-away word (still stored, comes back with undo). The merge must learn Details before Details is used.
5. One id space: the authoring app refuses a taken id of another kind of record; made offline on two devices, the later one is left out everywhere, silently (my first guess, silent everywhere, was wrong; corrected in the ADR before pushing). Trap for "FW Lite gets an entity later for a class the layer already stores".
6. Old server: refuses to sync while the project has a type of change it doesn't know: good. HOLE: a definition for a new class (MoForm) uses a known change, so an old
   server doesn't refuse and would delete the definition. Avoidable later: send it with a new change type. Nothing to change now.
7. Snapshot file without the new kinds: rule in ADR 0003 (missing = not known). Not built.
8. Two indexes, one writing system: owner rule written (writing system decides over a named index). Not built.
9. Field ids: both schemes computable from our definition, accents included. Tested.
10. Names: `ReversalEntry` clash known. Also same C# names: ReversalIndex, Allomorph, CustomFieldType (not stored).
11. What isn't recoverable: only what is ONLY in the .fwdata file, if that file is gone (grouping, show under, index of an entry, parts of speech of an index). Same as today's released format.
12. Known change with unknown members through a real old build: not tested here (OldBuildTests does it with develop).

## Wrong or overstated in the verdict

- "B gives a reference that it makes the id of its word": WRONG. It is computed from the word's id (namespace hash, LcmHelpers.CreateObject), random if taken. So two such devices already end with one reference. The real risk is the server beside such a device: ours makes random ids.
- "The rule for writing links back that differ is unwritten": WRONG. The sync splits the reference (EditVariantRef; test EditingOneLink_LeavesTheOtherAlone).
- "Mark the membership [InFwLite], that is the cure": overstated. null = "same as links" can't say grouping, repeats, loops. Five rules are needed (ADR 0005, decision 4), written and tested now.
- "Nothing must change, everything is free later": holds for stored data, with a real older build. But not "free" in code: definitions of new classes, id space, merges.

## State at the end

Lab 98600cb2e; #314 at 4e46a69a0 (documents only, so Fork FwLite didn't start; the platforms workflow was skipped). Worktrees kept: formats-attack, adr314, old61408.
Not built: index named by an entry, snapshot file of the sync with the new kinds, a sync with FieldWorks in either direction, merge of Details, the old app creating a deleted word again under its id.
