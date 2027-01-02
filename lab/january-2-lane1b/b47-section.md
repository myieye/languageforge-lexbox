**Added in the forty-seventh batch** (known limits of release 2, tried out). **No migration, no model version, no change type.** The next batch still takes model version 11.

- **Cured, in release 2 too:** when the server can't read the record of its last merge, the error told an admin to delete a folder. That could leave FieldWorks without an edit from FW Lite for good. Now it names a replacement record, and the next sync sends the rest.
- **Checked:** undoing a merge that FieldWorks has loses only what the app's note says. Retrying a stopped sync, three times at each of eight points, stores every change once and keeps later edits.

**Known limits, in the technical docs now:** don't reset a project between giving a merge up and the next successful sync. Don't run `sync-harmony` after a project's first sync was stopped; repeat the sync instead. Both can revert an edit from FW Lite.
