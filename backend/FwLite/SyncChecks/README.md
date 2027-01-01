# Sync checks

Tests that syncing FW Lite with FieldWorks loses and damages nothing. They judge the code against things it had no part in: what real FLEx users did to a project, and the raw files FLEx reads.

| Folder | What is in it |
|---|---|
| `RawFwData` | Reads a FLEx project's files without liblcm or our own code, and compares three versions of a project |
| `Projects` | Downloads test projects, builds the files of any commit, and opens copies in a temporary workspace |
| `Checks` | Runs one sync the way FwHeadless does, and decides whether what it left behind is right |
| `Replay` | Syncs what changed between two neighbouring FLEx commits |
| `Footprint` | Makes one edit, syncs it, and checks that nothing else changed |
| `Upgrade` | Opens and syncs projects made by old FW Lite releases. [Its own README](Upgrade/README.md) lists what can go wrong in an update. |
| `FlexJudge` | Lets FieldWorks' own code decide whether a project is all right after a sync |
| `GeneratedProjects` | Makes two FLEx projects: one that uses every lexicon property, and one with the oddities of old projects |
| `Twins` | Makes the same random edits in a FieldWorks project and in an FwLite project, without a sync, and compares both after each |
| `RandomFlex` | Makes random edits in FieldWorks, with LibLCM alone, and syncs them |
| `Simulator` | Several people sharing a project through FwHeadless. A test project of its own, with [its own README](Simulator/README.md). |
| `Exam` | Past and planted bugs as patches, to prove that the checks still catch them |

## Replay

For each pair of neighbouring commits, A and B:

1. **Forward:** import A into FW Lite, then sync B in. FW Lite must have what a fresh import of B has, and the files of B must not change.
2. **Backward:** sync the same change onto the FLEx project at A. Every property in its files is compared:

   | The result | Meaning |
   |---|---|
   | Matches B | Applied |
   | Still matches A | A bug if FW Lite supports the property. Otherwise it is backlog: counted, and unharmed. |
   | Matches neither | Bug |
   | Changed, though A and B agree | Bug |

3. **Repeat:** sync again after each. Nothing may be written.

What sync reports is never the evidence. The checks look at the files, at the changes stored in the FW Lite database, and at both projects read again after closing them. The number of changes sync reports is only compared with those facts.

Each object and its owner must also still agree on who owns what, and the grammatical info of a sense must be in its own entry. New objects that sync creates under another id are matched by owner, property and content. What FW Lite doesn't support may be missing from a new object, but it may not be wrong, and sync may not create objects that FLEx didn't.

A normal run replays 25 of the commits in `Replay/elawa-dev-flex.tsv`. `ReplayPairs` picks them so that together they cover as many kinds of change as possible, rarest first. All 521 had run by December 31, 2026. `lab-notes/replays.md` says on which commit, and what they found.

Sometimes FLEx and the sync rightly differ. Then the replay demands what has to happen instead:

- A wrong homograph number that FLEx left has to become right, and the homographs keep their order.
- FwLite can't edit sorting rules, so on the way back it has to take over those of the older FLEx project.
- A complex form reference without a type, components or a comment, and a variant reference without a main entry, aren't in FwLite. They have to stay as they were.

### Chains

Two commits can't show damage that builds up, or that comes from the order of things. `ChainRun` syncs a whole line of commits, one after another, into one FwLite project, and passes on the synced state as FwHeadless does.

- **After each step:** both sides must be equal, and the FLEx files unchanged. A difference that stays is reported once, at its first commit.
- **Every 20 steps, and when the sides differ in a new way:** FwLite must equal a fresh import, and a second sync must write nothing. The stored tables, and those after a replay of the history, must be as on a new device that gets everything at once and keeps every snapshot (`ProjectTables`). If something is wrong, it goes back and checks each step since the last full check.
- **`ChainDetours`:** skips from one kept state to a later commit, or takes the FwLite commits back to FLEx in portions. What the way back may find is in `chain-back.tsv`, by object.
- **`Simulator/ManyDevices`:** gives the FwLite commits to several devices in any order, with edits in between and clocks that often show the same time. The device to compare with gets them one after another, in an order that the test states itself.

A normal run syncs five stretches of the line, which together have every kind of change. The whole line has 511 commits and takes about 1.5 hours. It is kept in the cache, and each run goes on where the last one stopped:

```sh
SYNC_CHECKS_CHAIN_MINUTES=35 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~TheWholeChain_StaysEqualToFlex"  # progress in chain-elawa-dev-flex/steps.txt in the cache
SYNC_CHECKS_CHAIN_BACK="every 20" dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~TurnedRound"                # back to FLEx, writes back-every-20.txt
SYNC_CHECKS_CHAIN_BACK="seed 7 upto 12" dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~TurnedRound"          # the same in portions of random size
SYNC_CHECKS_CHAIN_CHECK_AGAIN=0-511 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~KeptStates"              # compares the kept states again, writes checked-again.txt
SYNC_CHECKS_CHAIN_SKIPS=1-20 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~WithStepsLeftOut"               # writes skips.txt
SYNC_CHECKS_DEVICE_CHAIN_STEP=511 SYNC_CHECKS_DEVICE_SEEDS=1000-1999 dotnet test backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj --filter "FullyQualifiedName~DevicesWithTheSameCommits"
```

### Real merges

Where two users of this project worked at once, its history has a fork and a merge by Chorus: 72 of them, listed in `Replay/merges.tsv`. In 49 both sides changed something that FwLite syncs, in 14 the same entry, and in 7 the same value. `MergeScenario` gives one side to FieldWorks and the other to FwLite, both from the common ancestor, and syncs once.

- **What is right:** `RawMerge` joins the files of both sides itself, by the rules under "Who wins" in the [simulator's README](Simulator/README.md). FLEx must then have exactly that, by the rules of `RawComparison`. Both sides must be equal, and a second sync must write nothing. Whatever gives way is counted.
- **What Chorus made of it** is only printed ("unlike real"), because Chorus has other rules.
- **`MergeKnownDifferences`** has what may differ. Each one looks at the object, and has the reason of a known failure of the replay.
- **Shared-out work:** `SplitWork` takes what users did in 5 to 40 neighbouring commits, and gives each piece of it to one side or the other: whole entries, single objects, or single values. The sides never touch the same, so the later commit is the one right result, and `RawMerge` has to come to the same.

A normal run has a few of both. The others add their results to `merges.txt` in the cache:

```sh
SYNC_CHECKS_MERGES=all dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~MergeTests.RealMerges"          # both ways round. Or commits of merges, with commas
SYNC_CHECKS_MERGE_SPLITS=1-100 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~MergeTests.SplitHistory" # about a minute for each seed
```

## Footprint

Each test makes one edit, in FW Lite or in FLEx, and states exactly which objects and properties may change on the other side, and to what.

1. **Edit:** it must change the property the test names, or the test fails as `NothingToActOn`.
2. **Sync:** any change that isn't expected is a finding, and so is an expected one that is missing. Then both sides must be equal.
3. **Second sync:** nothing may be written.
4. **Retry:** sync again from the synced state of before the edit, as after a failed Send/Receive. Nothing may change.

A crash ends the test. liblcm writes a changed object again in full, and that can change more than the edit. Such a test makes the same edit with liblcm alone in a copy, and sync may do what liblcm did (`ControlInFlex`).

An edit in FLEx uses liblcm, never our own code. FW Lite edits go through the same wrappers as in the app. `NoEditTests` sync the generated projects without an edit, imported whole or added after the import.

`FullEntryInFwLiteTests` and `FullEntryInFlexTests` make the same kind of edit in every text or list of an entry that has everything in it. A property that is new in FwLite fails there until `FullEntry` fills it in. An edit that FwLite saves differently from what was entered is a finding too, `EditNotSaved`.

### Add a scenario

Add a test to one of the `Footprint/*Tests.cs` classes. xunit runs classes in parallel, so keep them about equally long. Use `SyncedProject.Untidy` or `FilledIn` if they have the data: a scenario on sena-3 takes several times as long. A new object with a random id is called `new <class>`.

## FLEx as judge

The other checks compare with rules and values that we wrote. Here code from FieldWorks decides, in two ways.

**`FlexJudgeTests`** make every kind of edit in FwLite, in four syncs, and then ask the judges. A complaint counts only if it wasn't there before. Sena-3 is judged only before the first and after the last sync, because that takes minutes.

| Judge | If it complains, users get |
|---|---|
| The repair tool, which FLEx Bridge runs after every merge | Data that is removed or changed without asking |
| FLEx Bridge: splits the project, validates each file like Send/Receive does, and builds it again | A Send/Receive that is taken back each time, or data that nobody else receives |
| liblcm's rules: which objects need an owner, what FLEx offers for a reference, forms without a morph type, homograph numbers, headwords | Wrong or empty fields in FLEx, wrong numbers and headwords in the dictionary |

`EveryEdit` holds the edits. If FwLite starts to support another property, the test on the untidy project fails until it is edited there. `JudgesTests` damage a project file by hand, to show that each judge does complain.

**`SameEditTests`** make an edit in FwLite and sync it, and make the same edit in a copy with the code that FLEx's screens call. Both projects must then hold the same, also in what FwLite doesn't know of. Add a test there when sync replaces something that FLEx has a method for.

## Twins

FwLite edits FieldWorks projects through liblcm, and its own projects with its own code. Both should do the same. `Twins` makes the same edits in one of each, through the same wrappers as the app, and compares everything that the MiniLcm API shows after each step: a difference, an edit that only one of them refuses, and a text that neither shows as it was typed. At the end, one plan in five also makes the FwLite project again from its history.

It also compares each side with what the step means (`TwinIntent`: what it says is done, and nothing else has changed), because both can be wrong in the same way, and the FwData bridge with the objects of liblcm (`TwinFacts`), because the bridge could write and read something in the same wrong place.

A plan is a list of steps. Ids follow from the names in them: `e4` is an entry, `s` a sense, `x` an example sentence, `p` a part of speech, `d` a semantic domain, `t` a complex form type, `v` a variant type and `b` a publication. 1 to 3 exist at the start. A step about something that isn't there is left out.

| Step | Examples |
|---|---|
| Add | `add e4, lexeme seh ab, morph Root, sense s4`, `add s5 to e4 before s4, gloss en a, pos p1`, `add x4 to s4, sentence seh bold` |
| Edit | `set gloss en of s4 to b`, `set pos of s4 to none`, `set morph of e4 to Suffix` |
| Move, delete, merge | `move s4 to e5 before s5`, `delete x4`, `merge e4 into e5`, `merge e4 into e5, combine s4 s5` (s4 becomes part of s5) |
| Lists and links | `put d1 on s4`, `take t1 off e4`, `link s4 to e5 before e6`, `unlink s4 from e5`, `variant e4 of s5, type v4`, `hide e4 of s5`, `show e4 of s5`, `mark e4 of s5 as v4`, `unmark e4 of s5 as v4`, `comment e4 of s5 en to ab` |
| The lists themselves | `add p4, name en a`, `rename p1 en to b`, `delete p1` |
| Read | `find ab, everywhere, by relevance`, `list, where no-sense, sorted in ar, backwards, from 1 take 2`, `find a, count`, `list, index of e4` |
| Translations, pictures, custom fields | `add l101 to x4, text en a`, `set text en of l101 to b`, `add c4 to s4, caption en a`, `move c4 to s5`, `set plain en of s4 to a`, `set single en of e4 to a` |
| Only in FieldWorks | `allomorph seh ab on e4`, `reversal r4 en ab of s4` (FwLite gets it as from a sync) |
| Writing systems | `ws add de Analysis before en`, `ws move pt Analysis`, `ws rename en Analysis to ab` |
| Letters and the gloss table | `letters, sorted in ar`, `glosses en ab, where Senses.Gloss[en]!=a` |
| Close both and open them | `reopen`. FwLite makes its data again from its history. |
| Take the step before back | `undo`. Nothing of it may be left. Only FwLite can undo a merge, so the plan ends there. |
| Repeat the step before | `again`. FwLite may not store anything then. |

Changes in an entry are saved with the whole entry, as the editor does it. `, with its place` after `link ..., alone` also sends the place, as the sync does. `, alone` uses the call for just that one, and `, as patch` a patch. Steps with `&` between them are saved together. Texts have names, see `TwinTexts`.

`TwinRules` has every difference that is allowed, with its reason. When a random plan fails, it is shortened and printed. Copy it to `TwinPlans`, and if it can't be fixed now, its finding to `TwinKnownFailures`, with a condition that recognises its cause and not only the finding. The long run also prints what both sides refused: a kind of step that is refused often isn't tested. Random plans stop at the first difference, so a known one can hide what comes after it.

```sh
SYNC_CHECKS_TWIN_SEEDS=1-1000 SYNC_CHECKS_TWIN_WORKERS=3 SYNC_CHECKS_TWIN_OUTPUT=twins.txt dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter FullyQualifiedName~ManyRandomPlans
SYNC_CHECKS_TWIN_KINDS="add e,add s,set"  # only these kinds of steps, by their names in TwinGenerator
```

`SomeRandomPlans`, which the CI runs, always takes the same 25 seeds, so that nobody's run fails by chance. New seeds are for the long run above: about one plan in 250 still finds a small difference. If a change of the generator makes one of the 25 fail, treat it like any plan that fails. Use a folder in memory as `TMPDIR`. Both projects are made once and reset for each plan, and a merge costs a second, because liblcm can't undo it.

## Random edits in FieldWorks

`RandomFlex` does what a FieldWorks user can do in the lexicon, at random, and never through our bridge. After every few steps it syncs as FwHeadless does. FwLite must then show the same as FieldWorks, and in one plan of five the same as a new import. The FieldWorks files may not change, and a second sync may write nothing. In half of the plans somebody also edits in FwLite. A text that somebody typed may then only be gone if the other side typed in the same place, or if what it was in is gone. After a delete in FwLite only what went with it may be missing, and homograph numbers have to be right.

`FlexFields` lists every field of the lexicon from LibLCM's own model, and `flex-fields.tsv` has what sync does with each: `Synced`, `KnownGap` or `KeptUntouched`. A field that a new LibLCM adds fails `FlexFieldsTests` until it has a line there.

A plan starts with `in full` or `in untidy`, the two generated projects. Objects are named by class and number, such as `LexSense3`, or by the step that made them. Texts are those of `TwinTexts`.

| Step | Examples |
|---|---|
| Any field | `text LexSense3.Gloss en ab`, `value LexEntry1.DoNotUseForParsing 1`, `put X in Y.Field before Z`, `take X from Y.Field`, `point Y.Field to X`, `add LexSense o1 to LexEntry1.Senses` |
| Any object | `move LexSense3 to LexEntry2.Senses before LexSense1`, `delete X`, `merge X into Y` |
| As a screen does it | `word e1 MoMorphType1 qaa-x-alpha a b`, `complex e1 of e2`, `variant e1 of e2 none`, `relation r1 LexRefType1 e1 e2`, `pos X none`, `morphtype X Y`, `swap X Y`, `split LexSense3 e4`, `picture i1 to LexSense3 picture1`, `ws hide fr analysis ab` |
| Others | `undo`, `redo`, `sync` |
| In FwLite | `lite text X.Gloss en a`, `lite pos X Y`, `lite word w1 a`, `lite sense m1 to X a`, `lite move X to Y`, `lite delete X` |

```sh
SYNC_CHECKS_FLEX_SEEDS=1-400 SYNC_CHECKS_FLEX_WORKERS=3 SYNC_CHECKS_FLEX_OUTPUT=flex.txt dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter FullyQualifiedName~RandomFlexTests.ManyRandomPlans
SYNC_CHECKS_FLEX_KINDS="merge LexEntry,word,field LexSense.Gloss" SYNC_CHECKS_FLEX_FWLITE=30  # only these kinds of steps, by their names in FlexGenerator, and 30 % of them in FwLite
SYNC_CHECKS_FLEX_PLANS="in full;word e1 MoMorphType1 qaa-x-alpha a b;sync"   # with the test PlansToLookInto
```

CI always runs the same few seeds, so only a change can break them. New seeds belong in long runs.

It also prints how often each field was created, set, changed, cleared, moved and deleted, and how many pairs of edits met in the same word.

## Run it

```sh
dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj                                       # what CI runs
dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter "FullyQualifiedName~Footprint" # one part
SYNC_CHECKS_FULL_HISTORY=1 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj            # every commit, takes hours
SYNC_CHECKS_FULL_HISTORY=1 dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --filter 'DisplayName~after: "<commit>'
backend/FwLite/SyncChecks/Exam/run-exam.sh                                                    # put the past bugs back
```

Add `--logger "console;verbosity=detailed"` to see what each commit applied and left behind, and what each edit and its sync changed. `SYNC_CHECKS_SHOW_TEXT=1` also shows the values. They quote the project, so don't do that in CI.

- The first run downloads 750 MB and keeps about 20 MB of it, in `SyncChecks/cache` in the temp folder or in `SYNC_CHECKS_CACHE`.
- `SYNC_CHECKS_SHOW_OBJECTS=1` prints for each finding of a replay the object, and the ids or the number that the property had before, in FLEx's version and after the sync.
- `SYNC_CHECKS_KEEP_WORKSPACES=1` keeps the projects of each scenario in `SyncChecks/workspaces` in the temp folder, to look into a finding.
- The bundled Mercurial needs Python 3.12 or older as `python3`.

## When a run fails

- **`New:`** sync did something wrong that isn't listed. Fix it, or list it if it can't be fixed now.
- **`Known failure that no longer happens like this`:** it is fixed, or its count changed. Remove or correct the entry.
- **`UnlistedProperty`:** say in `RawFwData/FwLiteSupport.cs` whether FW Lite supports the property.
- **`NothingToActOn`:** the scenario proves nothing. Change it or remove it; it can't be listed.

### Add a known failure

Add it to `ReplayKnownFailures.cs`, `FootprintKnownFailures.cs`, `UpgradeKnownFailures.cs` or `FlexJudgeKnownFailures.cs`: the issue number, when it happens, and each finding as printed, with its count for each commit or test. It excuses only that finding, with that count, in those scenarios. This repository is public, so don't include any text from a project.

### Add a past bug to the exam

Undo its fix, save the diff as `Exam/<issue>.patch`, and put these lines above it: `Test:` with a filter for the scenario, and `Finding:` with what it must report. If the scenario is in the simulator, add `Project: Simulator/SyncChecks.Simulator.csproj`. Commit the patch, because the exam runs on a copy of the last commit, and run `run-exam.sh <issue>.patch`.

## Not covered

- Media files, and Send/Receive and syncing with Lexbox, which the simulator covers.
- Hiding a writing system in FW Lite, and text in hidden ones, which need #3204
- Whether the product waits for liblcm to finish writing before Send/Receive. The checks do wait.
- What liblcm only prints, such as a failed save. A failed save is still found, because the project is read again from disk.
- `.ulsx` files, the user's own keyboards and fonts
- Edits nobody made in this one project. FW Lite could stop syncing citation forms, literal meanings, components of complex forms, variants, references of example sentences, the text of translations, pictures, or the names of parts of speech, publications and morph types, and replay would still pass. `ReplayPairsTests` has the whole list. The footprint scenarios edit each of them, but only once and in small projects.
- Texts that both the import and sync read from FLEx in the same wrong way, in a property that replay doesn't see change
- Fonts of writing systems: a change that stays behind counts as backlog
- Whether results change without a network connection. liblcm looks up new writing systems online.
- Full isolation from the user's shared writing systems on Windows. Each workspace has its own, but liblcm still looks at the user's while it opens a project, and only on Linux and macOS can a process choose that folder.
- FLEx's screens, its parser and its dictionary export, which need Windows. What a finding means for them comes from reading their code.
