**Added in the forty-fourth batch** (what an independent reading of batch forty-three found). **No migration, no model version, no change type.** The next batch still takes model version 11.

- **Cured:** a meaning that only another word lists in a FieldWorks file was taken out of FW Lite by a sync, since batch forty-three reads each meaning once.
- **Tests:** the ids of `RandomHomographSyncTests` come from the seed, so a failure can be repeated. `EqualHomographNumbersTests`: homographs with the same number get different ones once something changes in their group.

**Known limits:** two homographs that have the same number on both sides keep it until their group changes, because a sync without edits must not write. Who deletes a meaning in FW Lite that the FieldWorks file lists twice, or a word that lists one, stops the sync until the file is built again; nothing is saved then.
