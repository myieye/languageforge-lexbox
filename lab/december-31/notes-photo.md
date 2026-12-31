# Photos lost by a deletion in FieldWorks, and the search for allomorphs

Findings 1 and 2 of `notes-tryout32.md`.

## Finding 1: #415, claude/media-still-in-use, from develop

- FwHeadless asks for a file again when something still uses it after FieldWorks deleted it. Only the server changes. The table of all orders is in the pull request, the rule in ADR 0001.
- **A second order was as likely as the reported one:** the word is merged, and FieldWorks deletes the file before it receives the word. FieldWorks then also deletes the file's object, so the other picture has no file at all.
- **Found by /code-review:** FieldWorks gives a free name to another file. A row that waits must then not stay at the old path, or two files are mixed up or overwritten.
- **Traps:** a project without writing systems (before its first import) can't list its words. Changes in `MediaFile.Metadata` of a stored row aren't saved, because its value comparer is missing (see the TODO in `MediaFileEntityConfiguration`). So a stored hash can't be trusted.

## Finding 2: #416, claude/search-allomorphs, on #328

- The search needed one line. New Word also drops what it can't explain, so it asks for the allomorphs of what was found.
- In the word list nothing shows why such a word was found.

## Tests

`MediaReuseSyncTests` needs Postgres on port 5433 with the password from `TestingServicesFixture`. A local cluster made with `initdb` is enough, Docker isn't needed.
