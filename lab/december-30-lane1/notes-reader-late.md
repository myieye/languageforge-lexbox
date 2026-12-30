# Independent read of the late parts step (#143, 426a70e91 + b07262408)

Own risk list, written before reading tests or the author's notes:

1. Same link twice: the dropped twin comes back after the kept one was removed on purpose.
2. A dropped loop link comes back after the other link of the loop was removed.
3. Two devices write the same undelete; between them the part was deleted, moved or reordered: the second write undoes that.
4. A deliberate delete of the part, older than the automatic undelete, arrives after it.
5. Word deleted again (known and unknown to the writer); restored twice; two overlapping delete/restore pairs.
6. App killed between sync and search: Lexbox (sync date) against folder/local sync (explicit commits, no second chance).
7. Second sync fails: status, comment read marks, notifications, sync date.
8. One entry that throws blocks all others, at every sync. A restore of a version (#302) on a live word: no delete to find?
9. Parts lost long ago come back when anything else touches that word.
10. Cost: scan of all commits and changes per word; first download; first folder join.
11. Example whose meaning was deleted on purpose; meaning moved between two deleted words.
12. Observer; no own commits; copied database file with the same client id.
13. Everything: merges, undo of merge, variants, pictures, reviewed marks, custom fields.
14. FieldWorks side: created again with the same id there; meaning deleted there.
15. Endless rounds: does any case write at every sync?

## State (13:30)

- Heads made here, not pushed until tests pass: worktrees /home/user/wt/late143 (#143), late-restore-entry-screens (#144), late-restore-version (#302), late-restore-in-history (#231), late325 (#325), late-lab-... (lab). #303 pushed: 19dbccee6 (constructors in the sync result tests; it began there in ad381513c, not in debfa7cd9).
- Fault 1 (risk 1, test failed first): two people add the same link, the kept one is removed on purpose, the dropped twin came back.
- Fault 2: a sync with more than 32,766 added parts: "too many SQL variables", caught and logged, so late parts silently stayed lost and the sync date was set.
- Fault 3 (cost): 1.2 s for each restored word in the sync, on every device that receives the restore. Now one look for all: 20 words 22.7 s -> 0.45 s (20,000 words, 200,021 changes).
- SyncServiceTests: the Lexbox sync against a fake server: late part comes back and is sent; second sync cut off; app closed in between.
- Random, 3 devices + server, no FieldWorks: 240 histories (seeds 100-105): missing in restored words 74 before, 1 now (a link to itself). 320 more (200-207): 3 of 103 automatic writes brought back something that somebody had deleted on purpose on another device before the writer could know. Same limit as a restore by the user (21 cases there).
- "Devices differ" (a missing example row) happens before too: Harmony PR 4.
- Tools: /tmp/run/late-reader (random tests, cost test, planted mistakes with MUT=n).
- Not fixed, by choice: writing the delete again when it arrives late would be an automatic step that deletes.
- Limit: folder or device syncs without Lexbox get no second chance when the app is closed between the sync and the search.

## End (14:45)

- Heads: #143 78d969a04, #144 01b13aaae, #302 78ac0e1d2, #231 a4010ec2f, #303 19dbccee6, #325 adeac1156, lab d95a1b961 (on everything 5f0d5495a). Tools: claude/lab-reader-late.
- CI, .NET build and tests green on #143 8b270747c, #144 6a635c6e9, #302 46d87ed6c, #231 c1326cd8f, #303 19dbccee6; the newer heads only add tests. Red in the viewer: long-select and entries-list in WebKit (#139). Queued: #325 (52769927061), lab (52769920107), new #143 and #144 runs.
- Lab at 9580bb90d: 102 restore and sync tests + 15 with FieldWorks pass locally. Its GetEntryIdsWithLostParts also follows stored states, because a merge changes parents without a change that names them; no random histories were run there.
- Real FieldWorks, 125 histories: 9 parts missing before, 0 now.
- Mistakes 1 (look into a dead word), 5 (same link exists) and 14 (first of two deletes) are still caught by no test; by reading they only cost a useless commit or nothing.
