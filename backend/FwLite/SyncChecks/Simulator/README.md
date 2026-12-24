# Sync simulator

Several people work on one project in FLEx and FW Lite, and the real FwHeadless merges their work. The tests check that nobody's edit gets lost.

```sh
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj                                         # what CI runs
SYNC_CHECKS_FULL_SIMULATION=1 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj           # everything
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~Oracle"    # seconds
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~FwLiteUser" # under a minute
```

It needs Linux and Python 3.12 or older as `python3`. No Docker, no Postgres. `SYNC_CHECKS_KEEP_WORKSPACES=1` keeps the files, as for the other sync checks.

Only the full run has these, and nothing starts it by itself:

- `TheServerSendsWhileALargeProjectIsStillBeingWritten`, on sena-3. The small project is usually written before anyone can read it.
- Four of the six orders in which three people can send a move, a delete and an edit

Tests run one after another, because Chorus and FLEx Bridge keep static state. The project, its first merge and the FLEx users' clones are made once, and each test gets copies. Nearly all the time went into starting Python: one Send/Receive runs `hg` about 25 times. So `PrivateRuntime` runs those commands through `chg`, which comes with Mercurial and hands them to an `hg` that is already running. The hub itself is a plain `hg serve`.

## Who takes part

| | Real | Replaced |
|---|---|---|
| `HeadlessServer` | `SyncHostedService`, `SyncWorker` and everything `AddFwHeadless()` registers | `SendReceiveService`, only to use another address (`HubSendReceive`) |
| `HgHub` | The bundled Mercurial over HTTP | hgweb's own setup and permissions |
| `LexboxHub` | Harmony's code that decides which commits a client lacks | Lexbox's API. It cuts times to microseconds, as Postgres does. |
| `LexboxDb` | FwHeadless's queries | Postgres, by SQLite with the tables that FwHeadless reads |
| `FlexUser` | liblcm, FLEx Bridge, Chorus and `chorusmerge` | FLEx itself |
| `FwLiteUser` | FW Lite's data model and sync with Lexbox | The app around it, and login |

`PrivateRuntime` gives Mercurial a .NET folder with only the version the tests run on. `chorusmerge` would otherwise pick an older one that is installed too, and fail.

## Where the evidence comes from

- What FLEx users would get is built from the files of the hub's last commit (`HgHub.ReadNewClone`), not from anyone's working copy.
- What FW Lite users would get is read from a database that was closed and opened again, and from a new download.
- What FwHeadless says about a merge (`SyncJobResult`, `LfMergeBridgeResult`) is never evidence.
- Tests that depend on a merge check that there is a merge commit and that `chorusmerge` ran.
- `World` reads every edit back from the stored files of whoever made it, and checks that what was sent is on the hubs before the server merges.

## Who wins

`FlexMergeTests`, `ThreeUserMergeTests`, `FwLiteUserTests` and `FwLiteScenarios` pin these rules. An edit that loses for any other reason is lost by a bug.

| Edits made at the same time | Result |
|---|---|
| Different fields, or different writing systems of one field | Both stay |
| Same field, two FLEx users | The second to send wins, and FLEx shows a note |
| Same field, two FW Lite users | The later one by the devices' clocks wins, whoever syncs first |
| Same field, FW Lite and FLEx | FLEx wins if it sent before the merge. If it sent during the merge, FW Lite wins, and FLEx shows a note. |
| Formatting of a text, and words elsewhere in the same text | The text is one value, so the second to send wins and the formatting is lost |
| Two reorders of one list, two FLEx users | The second to send wins |
| A reorder, and an added, edited or deleted item | Both stay |
| Delete and edit, two FLEx users | The edit wins, whoever sends first |
| Delete and edit, two FW Lite users | The delete wins |
| Delete and edit, FW Lite and FLEx | The delete wins if FLEx sent before the merge, and the edit if FLEx sent during it |
| FW Lite users move a sense and delete its old entry | It survives if the move was earlier, and goes with the entry if the delete was |
| Two FLEx users move one sense to different entries | It ends up in both, once under a new id |

A delete in FW Lite can also be undone by someone who never touched the entry. When a FLEx user merges with somebody else's work, Chorus changes `DateModified` of the entries it merges. If that is sent while FwHeadless merges, it counts as an edit of those entries.

## The oracle

`Oracle` gets a log of who edited what and what each author knew at the time (`EditLog`), and what was found in each place at the end. It never asks the product. Only edits whose authors didn't know of each other count as a conflict. Its tests are made-up histories with losses planted in them.

## Scenarios

`MergeScenarios`, `FaultScenarios`, `FwLiteScenarios` and `SaveScenarios` only say who does what. `World` keeps the log and judges:

1. **Right after each merge, before anyone else syncs:** both hubs must hold everything the server had. Later syncs can bring a stranded edit along and hide the bug, so these findings end in "(right after a merge)".
2. **At the end:** everybody syncs until nothing changes any more, in at most 6 rounds. Then these must agree with the log and each other: the hub's files, every user's device, a new download, and that download after replaying its history.
3. **Everything nobody edited** must still be as it was in the hub's files (`UntouchedData`).

A scenario states how many edits have to lose a conflict. Everything else that is lost is a bug, listed in `SimulatorKnownFailures` or new.

A crash is a copy of the server's files at that moment, which the next server starts with (`CrashImage`).

A failed Send/Receive leaves the server's FLEx project in one of two states:

| What fails | The server's FLEx project |
|---|---|
| Chorus's check of the files it has just committed | Goes back to the commit before, without the FW Lite edits |
| The merge with someone else's work | Keeps the FW Lite edits, because they are committed by then |

## Not covered yet

- Requests that never reach Lexbox, and answers to FwHeadless that get lost
- Whether the sena-3 scenario would lose the race on a slower disk. It proves that sending starts before the file is written, and the edits arrived each time.
- What the operating system hadn't written yet when the server was killed. A crash copy only has a half-written note of what is synced.
- Random histories
- Old versions of the app, media files and comments
- Two threads at once: steps run one after another, and overlap only where a test asks for it
