# Upgrade fixtures: projects made by old FW Lite releases

Each fixture is what FwHeadless keeps for one project (`fw/small/small.fwdata`, `fw/small_snapshot.json`, `crdt/small.sqlite`),
written by that release's own code. Opening one in today's code and syncing without edits must change nothing in FLEx.

| Fixture | Release | Last release before | Builds with |
|---|---|---|---|
| old-1 | v2025-08-07-7882f129 | Entry morph types; still saves the snapshot from FLEx instead of FW Lite (#1912) | .NET 9 |
| old-2 | v2025-09-16-d6631b22 | Several translations with ids (one text before) | .NET 9 |
| old-3 | v2026-05-06-9470018e | Homograph numbers, morph type table | .NET 9 |
| old-4 | v2026-06-24-8cfbce9c | Pictures, main publication, comments (also before extended semantic domains, 2026-09-01) | .NET 10 |
| old-5 | v2026-09-30-e9ac7733 | Harmony checkpoints and model versions, writing system collation | .NET 10 |
| old-6 | v2026-12-01-e0dd571c | Removal of the commit hash chain (latest release) | .NET 11 |

`clean` is fully synced. `pending` also has edits made in the old FW Lite that never reached FLEx: a note, a translation,
and a new entry with a sense and an example. `fixtures.tar.xz` holds all twelve: 0.7 MB, 41 MB unpacked.

## The project

`../../Projects/Small` is sena-3 cut to 32 entries and 322 semantic domains (54 MB to 2 MB), with every modelled field filled:
rich text with styles, two pictures, a second publication, an audio writing system, a custom sort order, a literal and an
empty translation, a complex form with two types and a sense as component. It also has fields FW Lite doesn't model
(pronunciation, subsense, bibliography, custom fields). Not in it: system collation locale, comments, custom views, plugins.

## Repeat it

    export DOTNET_ROOT=/root/.dotnet PATH=/root/.dotnet:$PATH      # SDKs 9.0, 10.0 and 11.0, from dotnet-install
    git fetch --filter=blob:none --shallow-since=2024-09-01 https://github.com/sillsdev/languageforge-lexbox '+refs/tags/*:refs/upstream-tags/*'
    git worktree add --detach .claude/worktrees/old-1 refs/upstream-tags/v2025-08-07-7882f129
    # old-1 to old-3 use Harmony as a submodule: check out `git rev-parse HEAD:backend/harmony` of sillsdev/harmony there
    today=$(./build.sh <checkout of develop>); old=$(./build.sh <worktree old-1>)
    ./trim.sh $today /home/user/testdata/sena/sena-3               # rebuilds Projects/Small
    python3 anonymize.py ../../Projects/Small/small.fwdata                 # removes people's names and notebook text
    ./make.sh $old ../../Projects/Small/small.fwdata fixtures/old-1        # about 10 s, 18 s for all of sena-3
    ./check.sh $today fixtures/old-1/clean                         # syncs twice, lists every raw change in FLEx

`make.sh` takes any .fwdata, so the full sena-3 works too. Rebuilding gives new random ids for writing systems and components.
`UpgradeFixture.dll sync-1912 <copy of a fixture> small` brings #1912 back, to prove the fixtures can fail.

## Results (develop 7777412, 2026-12-23, small and full sena-3)

| | Changes to FW Lite, small / full | Changes to FLEx |
|---|---|---|
| old-1 | 379 / 3113 | 0 |
| old-2 | 358 / 1943 | 0 |
| old-3 | 353 / 1924 | 0 |
| old-4 | 330 / 1797 | 0 |
| old-5 | 1 / 0 | 0 |
| old-6 | 0 / 0 | 0 |

No crash; the second sync never changes anything. `pending` gives exactly 3 changes to FLEx (the edits).
The FW Lite changes are new fields filling in from FLEx.

- FW Lite keeps outdated copies after upgrading from old-1 to old-4: `PublishIn[].IsMain` stays false and the semantic domains
  inside senses lack abbreviation and description. A fresh import has them. The sync compares these lists by id only.
- Opening old-1 to old-5 logs "no such column: w.IcuCollationRules" as an error: `SetupCollationInterceptor` reads writing
  systems before the migration runs, and catches the exception. Not in old-6, which already has that column.
- On full sena-3 a touched entry's `DateCreated` also changes, because LCM writes `2005-6-23` back as `2005-06-23`.

## For the check itself

- Replace `IMediaAdapter` as `tool/Program.cs` does. `LocalMediaAdapter` hashes the absolute path, so a moved fixture
  otherwise reports every picture as changed in FW Lite.
- Compare `WritingSystemStore/*.ldml` as well as the .fwdata; writing systems live there. `check.sh` doesn't.
- With #1912 back, old-1 to old-4 crash ("Cannot turn off the IsMain flag"), old-5 reports one FLEx change that is never
  written (collation is read-only), and old-6 can't notice. So assert on the reported count and exceptions too, not only on the raw file.
