# The 25 that need a person most

Ordered by what a missed mistake would cost, and how hard it is to repair. L is the lexbox fork, H the Harmony fork. "Forever" means that the format is stored and can't change after the release.

| | Pull request | Why |
| --- | --- | --- |
| 1 | L257 rebuild first (with H14, H15) | Rewrites every project of every user once. If it fails, it fails everywhere |
| 2 | H2 send the whole history when there is a gap (copied in L188) | Decides which commits every device gets. Only agents have read `MissingCommits` |
| 3 | L180 merge with FieldWorks in a copy | Decides whose edits win after a failed sync. Three readers in a row each found a way to lose edits, the fourth none |
| 4 | L267 with H16, go on when something can't be read | Decides when a change is skipped and when FieldWorks must wait. All later releases rest on it |
| 5 | H17 dynamic changes | The replay can now make changes of its own. Every device must reach the same result, forever |
| 6 | L288 merge words and meanings | Six stored types, forever. Each reader found one more fault, and one fix is only in #149 |
| 7 | L281 copied data and links | Changes how old changes are replayed in every project |
| 8 | L222 custom fields with FieldWorks | A mistake deletes texts in FieldWorks. One part was read by nobody but its author |
| 9 | L202 custom field storage (and L314) | Six stored types, forever. The choice of format is still provisional |
| 10 | L284 variants | Stored forever, and it writes to FieldWorks |
| 11 | L283 links follow their meaning | Decides which links in FieldWorks live |
| 12 | L233 reversal entries | Stored forever. Once an app can edit them, the server can't go back |
| 13 | L123 foreign keys (with L269) | Changes the tables of every project |
| 14 | L324 never sync what was read in part | Stops real projects until they are repaired. Search the logs before the release |
| 15 | L111 grammatical info of one meaning (with L171, L243) | Writes FieldWorks data that FW Lite users can't see |
| 16 | L304 reviewed mark | Stored forever. Its first release date matters: too early makes marks outdated |
| 17 | L308 subsenses | Stored forever, and the sync now puts meanings in an order on both sides |
| 18 | L143 restore a word | Four fixes on December 30 in what comes back and where |
| 19 | L214 refuse an older backup | Decides whether a project may sync at all. A wrong refusal needs an admin |
| 20 | L133 save what is typed (with L277) | Every edit of a word goes through it |
| 21 | L356 save whole or not at all (with H20) | Every save of a word goes through it. New today, and still changing |
| 22 | L259 note about the lexeme form | Stored forever, and read by few. The server goes first |
| 23 | L131 ids for example translations | Repairs stored data during a sync. Only Devin has read the matching |
| 24 | L315 links to join a project | Decides who gets into a project. New server tables. Switched off |
| 25 | L316 page for adding words | Must never lose a word. Can't be merged as it is (see problems.md) |

**Just below:** H3 (the time of every commit), L125 (search index of every project), L130 (runs at every opening), L148 (typing with input methods), L156 (says whether work is safe), L227 (which dictionary Paratext writes to), L293 (homograph numbers), L333 and L340 (stored forever, small).
