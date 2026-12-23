# Sync checks prototype

A rough prototype that tests the ideas in [plan.md](plan.md): checking FW Lite and FieldWorks sync against real project history and the raw `.fwdata` file, with no server or Docker. **Not meant to be merged.** The code is dense and only meant as a starting point.

- [plan.md](plan.md): the full plan
- [past-bugs-vs-checks.md](past-bugs-vs-checks.md): 121 past bugs and the check that should catch each one

## Build

Needs the .NET 11 SDK and Python 3.12 (for the bundled Mercurial). On Windows, run the scripts from Git Bash; there only the edit scenarios and the upgrade check have been tried.

```sh
./build.sh
```

## Edit scenarios

Makes about 20 edits, syncs each one twice, and reports damage, lost edits and echoes.

```sh
./run-edits.sh path/to/project.fwdata                             # everything
./run-edits.sh path/to/project.fwdata posShared,homograph         # some scenarios
./run-edits.sh path/to/project.fwdata moveExample 2577            # with a past bug switched on
```

- Several scenarios fail on today's code, because those bugs are still open.
- `sharedWs`, `deleteComplexForm`, `rollback2052` and `flexjudge` need setup of their own, so name them to get a meaningful result. `rollback2052` ends the run.
- Scenarios pick entries from the project, so one fails with "Sequence contains no matching element" if the project has nothing suitable.
- A crash can affect the scenarios after it. Run a suspicious one on its own.

Past bugs that can be switched on: 1887, 1912 (use with `noop`), 2035, 2052, 2252, 2304, 2318, 2367, 2374, 2577, 3145. Most need the last commit on this branch, which adds switches to the product code. Drop that commit before reusing anything here.

Two switches currently pass on sena-3 when they should fail:

- **1887** with `wsOrder`: sena-3 has only two vernacular writing systems, so the scenario moves the last one to where it already is. `wsOrder` tests nothing there, with or without the switch. It needs a project with three or more.
- **2577** with `moveExample`: cause unknown.

## Writing system scenarios

Added while checking [PR 3204](https://github.com/sillsdev/languageforge-lexbox/pull/3204), which syncs writing systems that were hidden or deleted in FLEx. Each changes the project's writing systems, so they are left out of a full run. Name one at a time:

```sh
SKIPNOOP=1 ./run-edits.sh path/to/project.fwdata deleteWs
```

`SKIPNOOP=1` skips the sync without edits that otherwise runs first. The project needs at least two vernacular writing systems. "Last" below means the last vernacular one.

Results on sena-3, on Windows:

| Scenario | What it does | develop | with PR 3204 |
|---|---|---|---|
| `hideWs` (already existed) | FLEx hides the last writing system | Sync crashes: "already exists" | Pass |
| `reshowWs` | FLEx hides it, syncs, then shows it again | Sync crashes in the setup | Pass |
| `hideDefaultWs` | FLEx hides the default writing system | Sync crashes: "already exists" | Fail: component headwords differ (1) |
| `swapDefaultWs` | FLEx moves the default writing system to the end | Fail: component headwords differ (1) | Same failure |
| `deleteWs` | FLEx deletes the last writing system | Fail: the sync adds it back to FLEx | Pass |
| `staleHide` | FLEx hides it and syncs, then syncs again from the snapshot taken before | Sync crashes in the setup | Pass |
| `staleDelete` | The same with a delete | Pass, but only because the delete was undone | Pass |
| `deleteWsUnsynced` | FLEx deletes it while FwLite has an unsynced edit in it | Fail: added back to FLEx | Reported as fail, but the text survives on both sides (2) |
| `editHiddenText` | FwLite edits text in a hidden writing system | Not compiled | Reported as fail, only for the custom field (3) |
| `hideWsLite` | FwLite hides a writing system | Not compiled | Pass |

1. FwLite's component headwords are empty where FLEx shows one. Not caused by the PR, because `swapDefaultWs` fails the same way without it.
2. The check flags the writing system going away in FwLite, which is what the delete asked for, and the custom field from (3).
3. Editing an entry also changes its `Plural` custom field in the raw FLEx file. `gloss` fails the same way on develop.

The last two use `WritingSystem.IsDisabled`, so they are only compiled when the code has it. After merging PR 3204 into this branch, change the 1887 switch in `WritingSystemSync.cs` from `return 0;` to `return;`, or it won't build.

### Upgrade

Creates the FwLite project with an old build, adds an unsynced edit, then syncs twice with a new build:

```sh
./run-upgrade.sh path/to/project.fwdata old/out/app new/out/app after
```

The last argument is when FLEx hides a writing system: `none`, `before` the old build imports, or `after`.

From develop to PR 3204, all three ended with both sides equal, the unsynced edit in FLEx and an empty second sync. With `after`, the old build's own sync crashes first and the new build recovers. The new build logs `no such column: w.IsDisabled` errors on opening the old project; the sync still completes.

## Other modes

Run from `out/app` with `HGDEMANDIMPORT=disable`:

| Command | What it does |
|---|---|
| `dotnet SyncChecks.dll asm <dir>/<name>.fwdata` | Builds the `.fwdata` file from a checked-out FLEx repository |
| `dotnet SyncChecks.dll chain <work> r1 r2 r3` | Replays history. Expects `<work>/fw/r1/r1.fwdata` and so on. |
| `dotnet SyncChecks.dll sr <work>` | Two copies edit, Send/Receive through a folder, and merge. Expects a `sena-3` repository at `<work>/hub/sena-3`. |
| `python3 compare-fwdata.py base target result` | Sorts every raw difference into applied, unsupported or bug |

`chain` syncs the change back onto each earlier commit too, so it changes the files in `<work>`. Give it copies.
