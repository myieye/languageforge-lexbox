# What release 1 holds

The page for the day of the release is [../groundwork.md](../groundwork.md).

## Pull requests
| | Pull request, commit | What it does | Conflicts |
| --- | --- | --- | --- |
| 1 | #257 f6147e286, with #130 and #244 | Rebuilds each project once. An app killed while updating a project can open it again, unless that device last opened the project before August 2025 | |
| 2 | #299 1d17de19b | A test only | |
| 3 | #123 ed1f779e9 | Example sentences survive when FieldWorks merges words. Migration | `SyncTests.cs` |
| 4 | #269 fd68cbde0 | A link to an unreadable meaning no longer stops an app. Migration | |
| 5 | #152 50586fc77, #159 0bac63384, #180 18c84a530 (with #161) | A failed Send/Receive no longer undoes newer edits. A project closes properly when its writing systems can't be saved | `LcmUi.cs` with #324, keep both |
| 6 | #267 9458a98b7 | Lexbox doesn't merge what it can't read | 4 files |
| 7 | #271 6e4c8b4da, #275 acb6b320f | The Sync dialog answers at once and says what FieldWorks lacks | 4 files |
| 8 | #119 5f29ba847 | A publication or complex form type that was added and deleted between two syncs no longer blocks them | `SyncTests.cs` |
| 9 | #282 263023afc | Faster imports, large saves and deletions | |
| 10 | #324 acabbae25 | A sync stops and names the record when FieldWorks' library could read a dictionary record only in part. Before, the rest looked deleted and was deleted on both sides | 4 files, keep both |
| 11 | #164 149e53139 | Projects that load or close at the same moment no longer break each other | none |
| 12 | #118 5b35d0006 | Deleting a meaning in FW Lite no longer deletes its submeanings, and a link to one of them no longer stops every sync. The same for domains and complex form types | `SyncTests.cs` |
| 13 | #138 95c58c70c, after #118 | A sync no longer hangs when a meaning was moved among its own submeanings. That also held up all other projects, because the server syncs one at a time | none |
| 14 | #158 319ac1661 | A list item or writing system without a name no longer stops the import or every sync | none |
| 15 | #258 ae1290397, after #180, and 913212918 for both together | When FwHeadless is stopped in the middle of a Send/Receive, for example by a deployment, the next sync no longer undoes what FieldWorks users have sent | 4 files; #258 says how |
| 16 | #436 e4da661bc | Recordings and pictures stay in FW Lite when a FieldWorks user chooses another folder for linked files. Before, the next sync took all of them out of FW Lite, or failed every time when the folder is on another drive | none |

Also 230881b90 (search): an older app that edits a word no longer leaves an old text in the search of a newer app.

**Older faults that could stop a project's sync for good or lose edits, cured only on this branch.** None changes what is stored.

| Fault | Now |
| --- | --- |
| Somebody hides a writing system in FieldWorks | It stays hidden there, and its texts are still synced |
| FW Lite links a meaning as a component while FieldWorks moves it to another word | The link is kept |
| FW Lite turns a component link around, for example from a→b→c to c→a→b | Links are removed before others are added |
| Both sides move the same meaning in FieldWorks | Send/Receive writes its conflict note and goes on |
| Mercurial can't be reached | The sync fails and says so. Before, it reported success with old FieldWorks data |
| A clock that was ahead is corrected | Commits that share a time are sent too (Harmony 2 and 9). Updating Lexbox alone helps devices that sync with it, except apps that report only their newest time |
| A clock finer than Lexbox's database keeps | Commits get whole microseconds (Harmony 7), so everyone orders them alike |
| A reset | Leaves a sign that the next version can see. This version doesn't act on it |
| An error on the way of a Send/Receive that worked | No longer counts as a failed one |
| Lexbox refuses FW Lite's wish to hear about changes, since .NET 11 (#160, on `claude/lab-release1-fixes`) | Changes of others arrive by themselves again, not only with the next own sync |

**What users see of it, besides the page:** submeanings of a meaning that was deleted in FW Lite stay in FieldWorks, one level higher. FieldWorks users see `FieldWorks Lite sync` with a short code in the project's history. Damaged people, notebook records, styles and paragraphs of texts stop nothing, but a damaged link from a word in a text to the dictionary does.

**All of it belongs together.** #267 needs #123 and #180, #269 and #275 need #267, and #324 needs #164. The conflicts are for who merges single ones after all. Compare with the branch at the end then.
