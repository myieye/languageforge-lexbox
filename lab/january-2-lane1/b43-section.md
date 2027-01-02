**Added in the forty-third batch** (random edits in FieldWorks projects with LibLCM as the judge, long chains of real commits, and what they found). **No migration, no model version, no change type.** The next batch still takes model version 11.

| Pair | Change |
| --- | --- |
| #437, also on develop | **Cured:** a word without a text that is part of a complex form could keep the word list, a word or a sync from being read until the app or server started again |
| Meanings that a FieldWorks file lists twice, also on develop | **Cured:** every sync of such a file stopped. Each meaning is read once now, in its own word. The file isn't changed |
| #243 | Moving a meaning no longer takes grammatical info from other texts if a stem name uses it too, and leaves none in the old word's list that is gone |
| #288 and #385 | A merge in FieldWorks into a word that FW Lite deleted is no longer reported as a change |
| Sorting and search | Invisible characters around a word don't change its place any more, as in FieldWorks projects |
| `SyncChecks` | New tests: random edits made in FieldWorks through LibLCM, and chains of commits from a real history, played for many devices. Accepted differences are listed beside them; some are only proposed |
| Long tests | `RandomVersionRestoreTests` and `LinkHistoriesTests` expect what the app does since batch forty: a picture of a deleted meaning comes back under a new id, and a rescued meaning keeps its links |

**Open:** two homographs can share a number after a stopped sync and a merge (`lab-notes/lane1-january-2/long-runs.md`). After two meanings are merged in a FieldWorks project, the open project sometimes misses a complex form, though the file is right.
