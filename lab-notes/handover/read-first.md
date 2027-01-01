# The pull requests that need a person most

By release, and inside each by what a missed mistake would cost. L is the lexbox fork, H the Harmony fork. "Forever" means that the format is stored and can't change after the release. Read the code on the release's branch; the pull request explains it.

## Release 1

| | Pull request | Why |
| --- | --- | --- |
| 1 | L257 rebuild first (with H14, H15) | Rewrites every project of every user once. If it fails, it fails everywhere |
| 2 | H2 send the whole history when there is a gap | Decides which commits every device gets. Only agents have read `MissingCommits` |
| 3 | L180 merge with FieldWorks in a copy, with L258 | Decides whose edits win after a failed sync, or after the server was stopped in one. Three readers in a row each found a way to lose edits, the fourth none |
| 4 | L267 with H16, go on when something can't be read | Decides when a change is skipped and when FieldWorks must wait. All later releases rest on it |
| 5 | L436 pictures and recordings in another folder | Decides which files a sync deletes for everybody. New on January 1, read by two agents |
| 6 | L324 never sync what was read in part | Stops real projects until they are repaired. Search the logs before the release |
| 7 | L123 foreign keys (with L269) | Changes the tables of every project |

## Release 2

| | Pull request | Why |
| --- | --- | --- |
| 1 | H17 dynamic changes, with L281 | The replay can now make changes of its own, also for old changes. Every device must reach the same result, forever |
| 2 | L288 merge words and meanings | Six stored types, forever. Nearly every reader found one more fault |
| 3 | L202 custom field storage, with L314 | Six stored types, forever. The formats were decided on December 31, after they were compared with the other design in code |
| 4 | L222 custom fields with FieldWorks | A mistake deletes texts in FieldWorks |
| 5 | L284 variants | Stored forever, and it writes to FieldWorks |
| 6 | L407 late text in merged words | The app writes by itself after a sync, in somebody's name. Each of its first readers found a fault |
| 7 | L391 and L385 what comes late for a word that FieldWorks merged or deleted | They bring things back in both, and guess what FieldWorks did, because it keeps no record of a merge |
| 8 | L283 links follow their meaning | Decides which links in FieldWorks live |
| 9 | L233 reversal entries | Stored forever. Once an app can edit them, the server can't go back |
| 10 | L111 grammatical info of one meaning, with L171 and L243 | Writes FieldWorks data that FW Lite users can't see |
| 11 | L133 save what is typed | Every edit of a word goes through it |

## Later

| | Pull request | Why |
| --- | --- | --- |
| 1 | L399 a save is refused when somebody changed the same text, with L277 and L185 | Everything about lost text hangs on these three. Read `ReplacedValues.cs` and `autosave.svelte.ts` side by side |
| 2 | L365 page for adding words | Must never lose a word. It has its own store on the device |
| 3 | L356 save whole or not at all (with H20) | Every save of a word goes through it |
| 4 | L304 reviewed mark, L308 subsenses | Stored forever. Too early a release makes marks outdated |
| 5 | L333 and L340 default view and read-only fields | Stored forever, small |
| 6 | L415 files that are still used | Decides which files the server deletes |
| 7 | L143 restore a word, L406 restore a meaning | What comes back, and where |
| 8 | L259 note about the lexeme form | Stored forever, and read by few |
| 9 | L214 refuse an older backup | Decides whether a project may sync at all. A wrong refusal needs an admin |
| 10 | L131 ids for example translations | Repairs stored data during a sync |
| 11 | L315 and L317 links to join a project | Decide who gets into a project. New server tables. Switched off |
| 12 | L371 a meaning moved into a word that FieldWorks deleted | Needs your decision: an exception to "a delete wins" |

**Just below:** H3 (the time of every commit), L125 (search index of every project), L148 (typing with input methods), L156 (says whether work is safe), L227 (which dictionary Paratext writes to), L293 (homograph numbers).
