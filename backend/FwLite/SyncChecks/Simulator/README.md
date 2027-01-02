# Sync simulator

Several people work on one project in FLEx and FW Lite, and the real FwHeadless merges their work. The tests check that nobody's edit gets lost.

```sh
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj                                         # what CI runs
SYNC_CHECKS_FULL_SIMULATION=1 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj           # everything
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~Oracle"    # seconds
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~FwLiteUser" # under a minute
```

It needs Linux and Python 3.12 or older as `python3`. No Docker, no Postgres. `SYNC_CHECKS_KEEP_WORKSPACES=1` keeps the files, as for the other sync checks.

Only the full run has these, and nothing starts it by itself. [Random plans](#random-plans) have a longer run of their own.

- `TheServerSendsALargeProjectOnlyWhenItIsWritten`, on sena-3. The small project is usually written before anyone can read it.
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

`PrivateRuntime` gives Mercurial a .NET folder with only the version the tests run on. `chorusmerge` would otherwise pick a newer one that is installed too, which the server's image doesn't have.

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
| FW Lite moves a sense or example into something that FLEx deletes | What it was moved into comes back in FLEx |
| FW Lite users move a sense and delete its old entry | It survives if the move was earlier, and goes with the entry if the delete was |
| Delete and edit in FW Lite, and an edit in FLEx that is sent after that merge | FLEx brings the object back with the FLEx edit only |
| Two FLEx users move one sense to different entries | It ends up in both, once under a new id |
| Somebody moves a sense to another entry, in FLEx or FW Lite, and a FLEx user edits it | It ends up in both, once under a new id: without the edit in the new entry, with it in the old one |
| A sense or entry is deleted, and a FLEx user who knows neither of that nor of an edit before it changes something in it | It comes back as that user has it, without the edit before it |

A delete in FW Lite can also be undone by someone who never touched the entry. When a FLEx user merges with somebody else's work, Chorus changes `DateModified` of the entries it merges. If that is sent while FwHeadless merges, it counts as an edit of those entries.

## The oracle

`Oracle` gets a log of who edited what and what each author knew at the time (`EditLog`), and what was found in each place at the end. It never asks the product. Only edits whose authors didn't know of each other count as a conflict. Its tests are made-up histories with losses planted in them.

## Scenarios

`MergeScenarios`, `FaultScenarios`, `FwLiteScenarios` and `SaveScenarios` only say who does what. `World` keeps the log and judges:

1. **Right after each merge, before anyone else syncs:** both hubs must hold everything the server had. Later syncs can bring a stranded edit along and hide the bug, so these findings end in "(right after a merge)".
2. **At the end:** everybody syncs until nothing changes any more, in at most 6 rounds. Then these must agree with the log and each other: the hub's files, every user's device, a new download, and that download after replaying its history.
3. **Everything nobody edited** must still be as it was in the hub's files (`UntouchedData`).
4. **Everything else in FW Lite**, also what the oracle doesn't read: each device, the server's own FW Lite project and a replay of the history must show the same as a new download. Every entry must be in the search index with its current texts, and every commit must name whoever made the edit (`CommitAuthors`).

A scenario states how many edits have to lose a conflict. Everything else that is lost is a bug, listed in `SimulatorKnownFailures` or new.

A crash is a copy of the server's files at that moment, which the next server starts with (`CrashImage`).

A failed Send/Receive leaves the server's FLEx project in one of two states:

| What fails | The server's FLEx project |
|---|---|
| Chorus's check of the files it has just committed | Goes back to the commit before, without the FW Lite edits |
| The merge with someone else's work | Keeps the FW Lite edits, because they are committed by then |

## Both sides change one word

`BothSidesTests` makes 66 edits in FieldWorks and 54 in FwLite, and combines each with each: texts, grammatical info, meanings, subsenses, examples, pictures, recordings, links, whole words, merges and reversal entries.
Every pair has a word of its own, so one Send/Receive does hundreds of them. The FieldWorks edit arrives before the sync, during it, while a merge waits, after it (then the FieldWorks user's
Chorus merges), or after Chorus has merged it with another FieldWorks user's. Or the FwLite edit arrives late: during the sync, or while a merge waits, and then the server restarts too.

A picture or recording counts as what is in its file, on each side. FwLite's files are uploaded through FwHeadless's own code, before, during or after the merge that needs them.

`WordJudge` compares the word before, each person's word and the result, value by value, and doesn't know what the edits were. A normal run takes every 16th pair of five timings. When FwLite's edits arrive after the server has read its state, two different moves in one word both stay, so there the judge accepts only the order with both.
It always wants a working sync, the same word everywhere, nothing to do for a second sync, and a history that replays to the same. Nothing may be gone that FwLite only moved. If nobody deleted or moved anything, it also wants every edit in its place.

```sh
SYNC_CHECKS_FULL_SIMULATION=1 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~SurveyOfPairs&DisplayName~DuringTheSync" --logger "console;verbosity=detailed"
```

This prints everything that isn't as if nobody had been in the way, for all pairs, in about 12 minutes for each timing. `BOTH_SIDES_CASES="gloss x word-deleted;note x "` picks pairs, `BOTH_SIDES_PART=1/4` a quarter,
and `BOTH_SIDES_OUTPUT` is a folder for the list. `OnlyFlexXFirst` and `OnlyFlexXSecond` make both edits in FieldWorks, to see what Chorus does without us: it doubles what one person moves or merges
while the other edits it, drops the grammatical info of a meaning that comes back, and brings back a word without its links.
The second FieldWorks user then makes the change that the sync makes in FieldWorks' data, such as a meaning moved to another word, also where FieldWorks has no command for it.
Compare `OnlyFlexXFirst` with `DuringTheSync` and `WhileAMergeWaits`, and `OnlyFlexXSecond` with `AfterTheSync`. Chorus's result for a meaning moved to a new word differs from run to run, because the word gets a random id.

Orders are judged among siblings: when FieldWorks swaps two subsenses and FwLite moves another meaning first, both have to be there. That is what two FieldWorks users get.

## Random plans

`RandomRuns` lets two to four devices edit one small project at random and sync with Lexbox: people who are offline for a while, wrong clocks, lost answers, two devices of one person, and few objects, so that the edits collide. FLEx, Mercurial and FwHeadless have no part in it, so a plan takes a second or two instead of a minute.

```sh
dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~RandomRuns"        # 30 fixed seeds, about a minute
SYNC_CHECKS_SEEDS=1000-1999 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~ManyRandomPlans" --logger "console;verbosity=detailed"
```

The second one tries every seed in the range and prints each kind of failure once, with all its seeds. `SYNC_CHECKS_SEEDS_WITH_OPEN_BUGS=1` adds steps that are known to go wrong, which plans avoid otherwise: syncs in the background, clocks that are more exact than Lexbox stores, entries without a lexeme form, and places between two items with the same position. Drop these exceptions from `PlanGenerator` when the bugs are fixed.

**How a plan is judged.** Here the order of the commits decides everything, so `ExpectedProject` works out the one right result from the log and the commits' times, without the product. A device must show that after each of its steps, with what has reached it so far. At the end everybody syncs until nothing changes. Then all devices and a new download must show the same and have every commit, and replaying the whole history (`DataModel.RegenerateSnapshots`) must change neither what they show nor their snapshots.

**When one fails.** The test shortens the plan as long as it fails in the same way, which can take minutes, and prints it. If several of the fixed seeds fail, only the first is shortened. Filter for one of the others, such as `DisplayName~"seed: 17"`, to get a plan for it. For example:

```
a joins
b joins
a moves s1 to e3
b deletes e1
a syncs
b syncs
```

- `opened before a sync` after an edit means that the user opened the entry, others' edits arrived, and then the user saved.
- A step is `<device> <what it does>`. `PlanRun` has all of them. `a2` is the second device of `a`.
- `e` is an entry, `s` a sense, `x` an example sentence, `p` a part of speech and `d` a semantic domain. A project starts with three entries: `e1` has `s1` and `s2`, and `s1` has `x1` and `x2`, and so on.
- `(only in the tables)` after a finding means that the snapshots are right and the tables made from them are not. `(until a replay)` means that both were wrong, and that a replay corrects them.

**To keep it,** copy the lines into a new test in `PlanScenarios`. If it is an open bug, list it in `SimulatorKnownFailures` under that name.

`SimulatorKnownFailures` also lists the fixed seeds that run into an open bug. When you change `PlanGenerator` or `CreateStart`, every seed does something else, so correct that list. It may only name bugs that have a scenario of their own.

## Random merges

`RandomMergeTests` also has two FLEx users and the server. Everybody edits three entries at random, some of them sync, and the server merges three times, while somebody else edits and syncs. `World` judges it as it does a scenario, except that any edits made at the same time may win or lose against each other. A seed takes a minute, so a normal run has only one:

```sh
SYNC_CHECKS_MERGE_SEEDS=1-10 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~RandomMerge" --logger "console;verbosity=detailed"
```

It prints what they did, but doesn't shorten it. It leaves out what is known to go wrong: deleting whole entries in FW Lite during a merge, parts of speech, and FLEx users moving senses to other entries. A sense that Chorus left in two entries counts as one (`DoubledSenses`), so nothing in either may be lost. `SameAsFlexUsersTests` shows that two FLEx users get the same. Two items with the same position (`EqualOrder`) aren't reported.

## Random merges and the recovery

`RandomMergeRecoveryTests` runs the random merges, undos and edits of `RandomMergeSyncTests` through the real `SyncWorker` and `PendingMergeService`. It stops many of the syncs: after any number of writes, at any step between recording the merge and replacing the snapshot, in any step of a Send/Receive, or because Lexbox is gone. Both sides may edit while that sync runs, and before the next one. Between syncs, FwHeadless may start, sync only with Lexbox, get a file that isn't committed, or lose its repository. In the end nothing may be lost, both sides must be the same, and the next sync must have nothing to do.

```sh
MERGE_RECOVERY_SEEDS=100-139 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~RandomMergeRecovery"
```

Send/Receive is `FakeHgHub` here, because the real one would take minutes for each seed. It doesn't merge like Chorus. So while FwHeadless has a merge that FieldWorks users can't get yet, they edit only words which that merge doesn't touch. `KilledMergeScenarios` covers the real Send/Receive.

## Not covered yet

- Requests of FwHeadless that never reach Lexbox, and answers to it that get lost
- What the operating system hadn't written yet when the server was killed. A crash copy only has a half-written note of what is synced.
- In random merges: crashes, wrong clocks, and everything that the section above leaves out
- `SendReceiveService` itself. `HubSendReceive` has a copy of how it counts the commits that wait.
- In random plans: pictures, translations, comments, publications, complex form types, writing systems, formatting, syncing without Lexbox, and an app that is killed while it saves
- Old versions of the app, comments, and media files outside `BothSidesTests`
- Two threads at once: steps run one after another, and overlap only where a test asks for it
