A word with a typed lexeme form and only a recorded citation form was named by the address of its recording in links and history. So was a word with recordings only. `Entry.Headword()` now skips recordings in both forms, and the FieldWorks side does the same in `LcmHelpers`.

**Based on #281,** because the name is stored with the links when a change is applied. #281 already rebuilds all snapshots in its unreleased model version, so this needs no version of its own. On `develop` it would.

**Tests:** 3 unit tests for the name and 2 for links in a FieldWorks project. Not run here: a sync of an existing project with such a link.
