# Upgrade checks

Projects made by six old FW Lite releases, opened and synced with today's code. [fixtures](fixtures/README.md) says how they were made.

Each test runs for every release, in about 10 seconds:

| Test | Who is updated when |
|---|---|
| `EditsOnBothSides` | Everything was synced before the update. The first sync may not touch FLEx, and the second may do nothing. Then both sides edit. |
| `OldSyncedStateRestored` | After the update, an admin goes back to the synced state of the last commit before it. Then FLEx edits a morph type. |
| `EditsWaitOnTheServer` | The server is updated between FW Lite edits and their sync |
| `SentByTheOldApp` | The server is updated and syncs. Then a device sends older edits, still with the old app. |
| `SentByTheUpdatedApp` | The same, but the device is updated before it sends them. Then it gets what the server added, and both must show the same. |
| `SentWithNewerEdits` | The same, but the server has stored over 250 changes since, and the device sends a new edit along with the old ones. |
| `OtherEditsSentByTheOldApp` | Like `SentByTheOldApp`, with deletes, a new order and other edits that no fixture has. They are written by hand, not by an old release. |

## What it compares with

- What the old release knew: the synced state it wrote itself (`small_snapshot.json`), read as plain JSON. What it recorded wrongly is corrected in `OldProject`, value by value.
- The commits, changes and project data, read from both databases with SQL. The update may not change them.
- The raw FLEx files. Only the listed edits may change them.
- FW Lite after a restart, and again after making everything new from its history.

## What can go wrong

| Risk | Covered by |
|---|---|
| A migration loses or changes data | Comparing with the old state after opening. Only `old-6` can show it for entries: the others are made again from their history on opening, which heals the tables. |
| A migration loses history, or its order | Comparing the commits |
| An old type of change can't be read, is skipped as unknown, or applies in another way | Comparing after opening, and after a replay. The projects hold only the 13 types that an import and three edits make. `ChangeDeserializationRegressionData` in `LcmCrdt.Tests` has all types, but only checks that they can be read. |
| FW Lite's data isn't made again when it has to be, or a restart shows something else | Restarting and replaying a copy after opening and after the last sync |
| Harmony puts late edits in the wrong place, or devices end up different | The tests in `LateEditsTests` |
| The search index is lost or outdated | Reading it with SQL: lexeme forms, citation forms, glosses and definitions |
| An old synced state is read wrongly, so sync takes old data for new or for deleted | The first sync: nothing the old release knew may change on either side. The state of `old-1` to `old-3` has no list of morph types. No release saved an empty one by itself, but going back to a commit from before morph types does. |
| A device forgets its server, its user, its downloaded files, or what it has synced | Comparing them after opening. `OldProject` adds them, because the fixtures were made without Lexbox. |
| New fields are filled from FLEx again and again | The second sync |
| FLEx files are written without a cause | Comparing them after opening and after each sync |
| Something is only logged | Logged errors are findings, and a failed model version update throws, as in FwHeadless |

## Not covered

- An old server or an old app that gets commits from a newer one. That runs old code, which this build doesn't have.
- Going back to an older release. `RemoveCommitHashChain` rules that out on purpose.
- Most types of change that neither the projects nor `OtherOldEdits` have, such as moves and those for pictures, comments, custom views and plugins. Releases that can make them are worth a new fixture.
- An update that is interrupted, two processes that update the same database, and how long an update of a large project takes
- Data that FLEx itself migrates to a newer model version: all six have today's
- The list of projects (`project-cache.json`), logins and downloaded media, which are outside a project

## Add a release

Make a fixture when a release has changed the database, the types of change, or the synced state. Add it to `UpgradeTests.Releases`. A finding that is right to leave goes in `UpgradeKnownFailures.cs`.
