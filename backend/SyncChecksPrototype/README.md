# Sync checks prototype

A rough prototype that tests the ideas in [plan.md](plan.md): checking FW Lite and FieldWorks sync against real project history and the raw `.fwdata` file, with no server or Docker. **Not meant to be merged.** The code is dense and only meant as a starting point.

- [plan.md](plan.md): the full plan
- [past-bugs-vs-checks.md](past-bugs-vs-checks.md): 121 past bugs and the check that should catch each one

## Build

Needs the .NET 11 SDK and Python 3.12 (for the bundled Mercurial). Only tried on Linux.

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

## Other modes

Run from `out/app` with `HGDEMANDIMPORT=disable`:

| Command | What it does |
|---|---|
| `dotnet SyncChecks.dll asm <dir>/<name>.fwdata` | Builds the `.fwdata` file from a checked-out FLEx repository |
| `dotnet SyncChecks.dll chain <work> r1 r2 r3` | Replays history. Expects `<work>/fw/r1/r1.fwdata` and so on. |
| `dotnet SyncChecks.dll sr <work>` | Two copies edit, Send/Receive through a folder, and merge. Expects a `sena-3` repository at `<work>/hub/sena-3`. |
| `python3 compare-fwdata.py base target result` | Sorts every raw difference into applied, unsupported or bug |

`chain` syncs the change back onto each earlier commit too, so it changes the files in `<work>`. Give it copies.
