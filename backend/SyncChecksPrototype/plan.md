# FieldWorks Lite backlog: sandbox and confidence plan

Dec 22, 2026

## Summary

Claude can build out the FieldWorks Lite (FwLite) backlog in an isolated sandbox, provided a set of automatic checks is built first. The checks replace line-by-line code review as the main protection for users’ data. You steer the product by using the build every day or two.

Rough versions of the checks have already been tried. They caught all 23 past or still-open bugs they were run against, one of them only after a check was added. The sandbox needs no server and no Docker.

**The order is:** build the checks, fix what they find in today’s code, then build features one at a time. Nothing reaches upstream `develop` or real users until the exit test passes.

### Decisions needed

| Decision | Recommendation |
| --- | --- |
| Which projects can be used for testing? | Start with the test projects CI already downloads. Add three to five varied real projects later, run on your own machine, with only counts shown to Claude. |
| Which features come first? | Morph types, then variants, grammatical info and allomorphs, then custom fields. |
| Can one long-lived branch on your fork replace the 50 open staging PRs? | Yes: fold in the useful ones and close the rest. |
| Who records example edits in real FLEx? | You or a colleague, about five to ten edits per feature. |

## The checks

Six checks cover what matters, and each one catches problems the others miss. They judge the build against things no agent wrote: real project history, raw FLEx files, past releases and FLEx’s own code.

| Check | What it does | Best at catching | Can’t see |
| --- | --- | --- | --- |
| **Replay** | Steps through a real project’s FLEx history. Syncing each commit must give the same result as importing it fresh. | Real edits that sync wrongly or not at all | Edits nobody made in that project |
| **Footprint** | Makes an edit, syncs, and compares the raw FLEx file. Only what should change may change, and a second sync must do nothing. | Damage to data FwLite doesn’t know about | A wrong value in a field that was allowed to change |
| **Upgrade** | Opens projects made by old releases in the new build and syncs with no edits. Nothing in FLEx may change. | A new field wiping existing data | Problems that need new edits |
| **Simulator** | Several FwLite and FLEx users edit, merge, crash and go offline. Everyone must end with the same data and no lost edits. | Lost edits and users drifting apart | Both sides misreading FLEx the same way |
| **FLEx as judge** | Makes the same edit through FwLite and through FLEx’s own code. The results must match. | Features that mean something different in FLEx | Sync and timing problems |
| **Screen** | Compares what the app shows with what is stored. | A correct file shown wrongly | Sync problems |

### How replay works

For each pair of neighbouring commits, A and B:

1. **Forward:** import A into FwLite, then sync B in. The result must equal a fresh import of B.
2. **Backward:** apply the same change to FLEx project A. The result must match B.
3. **Repeat:** sync again. Nothing may change.

### Protecting data FwLite doesn’t cover

Every property in the raw FLEx file is compared across A, B and the result. New objects get new ids, so they are matched by position.

| The result | Meaning |
| --- | --- |
| Matches B | Applied correctly |
| Still matches A | Not supported yet, and unharmed. This count is the backlog. |
| Matches neither | Bug |
| Changed, though A and B agree | Bug: something was damaged |

Real history only covers edits people made. A second test project therefore has every FLEx field filled in, using the field list in FLEx’s own library (liblcm). Any field not marked as supported, ignored or backlog fails the run.

### Additions the past bugs showed are needed

The original checks would have missed 47 of 121 past bugs. These additions cover 35 of them.

|  | Addition | Extra bugs covered |
| --- | --- | --- |
| A | Check the changes written, not only the end result | 2 |
| B | Include media files in every scenario | 8 |
| C | Compare every file in the FLEx repository, not only the main data | 1 |
| D | Add an untidy project: missing names, styled text, odd links | 4 |
| E | Add a very large project, with time limits | 3 |
| F | Ask both sides the same question: searches, filters, headwords, list order | 4 |
| G | Hostile conditions: wrong clocks, restored backups, two windows, daylight saving | 6 |
| H | Test the screen, including updates arriving while someone types | 6 |
| I | Run the merge scenario once inside the shipped container | 1 |

### Keeping the checks honest

- **Separate home:** allowed-field lists, exceptions and approved results live where the building agents can’t edit them.
- **Visible changes:** any new exception comes to you as one plain sentence to approve.
- **Permanent exam:** the past bugs are put back in regularly, and the checks must still fail on them. Each new bug joins the list.
- **One status page:** it shows bugs (must be zero), unsupported data by type (should shrink), and what has been tested.

## Evidence so far

The approach works on today’s code, on a normal Linux machine with four cores. Everything was run in temporary scratch copies, and no repository was changed.

| Question | Result |
| --- | --- |
| Can FLEx-style Send/Receive run without a server? | **Yes.** Two copies of sena-3 edited the same entry and synced through a plain folder. After a real merge, both had both edits. |
| Does history replay work? | **Yes.** 13 of the 14 commits tried replayed with no echo changes. The other hit a real, unreported bug. |
| Is it fast enough? | **Yes.** About 3–6 seconds per commit for both directions, with three runs in parallel. Starting up takes another 15–20 seconds. |
| Is unsupported data left alone? | **Yes, in the five commits compared.** Only date formatting changed unexpectedly. |
| Can FLEx’s own repair tool act as a judge? | **Yes.** It takes about 5 seconds per file, with the same warnings before and after a sync. |
| Can a FLEx project be rebuilt from FwLite alone? | **Not yet.** It stops when an entry refers to a component that doesn’t exist yet. |

### Would it catch past bugs?

About 3,500 issues and PRs in Lexbox, Harmony and the forks were searched, and about 275 were read. They describe 121 separate bugs that lose, change, hide or block data.

|  | Bugs |
| --- | --- |
| Recreated or still open, and caught in a real run | 23 |
| Should be caught, judged from reading only | 52 |
| Caught once the nine additions are in place | 34 |
| Need an ordinary test instead | 12 |
| **Total** | **121** |

The 23 real runs include the worst past failures:

- **“Publish In” values wiped in FLEx** ([#1912](https://github.com/sillsdev/languageforge-lexbox/issues/1912)).
- **FwLite edits lost after a rolled-back Send/Receive** ([#2052](https://github.com/sillsdev/languageforge-lexbox/issues/2052)).
- **FLEx edits silently dropped in a merge** ([#2508](https://github.com/sillsdev/languageforge-lexbox/issues/2508)). Every Send/Receive reported success while a comment disappeared.

One recreated bug slipped through at first: pointless reorder changes ([#2304](https://github.com/sillsdev/languageforge-lexbox/pull/2304)). It was caught after addition A. One alarm was false: deleting a part of speech also clears it from FLEx’s word analyses, which is expected.

### Bugs open today

Eleven of the 23 are in today’s code and need fixing before the checks can start green:

- Clearing text in a writing system whose code ends in a digit (such as `es-419`) breaks the whole sync. No existing issue was found.
- A writing system hidden in FLEx breaks every sync ([#3204](https://github.com/sillsdev/languageforge-lexbox/pull/3204)).
- A component linked to a sense of another entry crashes sync ([#3237](https://github.com/sillsdev/languageforge-lexbox/pull/3237)).
- Changing one sense’s part of speech changes other senses that share it ([#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246)).
- Homograph numbers drift, morph type edits don’t reach FLEx, and a first component gains an extra type (all #3246).
- Circumfixes are created without FLEx’s left and right parts ([#3224](https://github.com/sillsdev/languageforge-lexbox/issues/3224)).
- A writing system used in both lists gets out of sync ([#2770](https://github.com/sillsdev/languageforge-lexbox/issues/2770)).
- Translations without ids get different ids on each side ([#2868](https://github.com/sillsdev/languageforge-lexbox/issues/2868)).
- Part of speech abbreviations aren’t synced ([#3091](https://github.com/sillsdev/languageforge-lexbox/pull/3091)).

## The sandbox

The sandbox is one folder and a few ordinary processes, on your machine or in a cloud session. It has no route to staging, production or real users.

| Part | Stand-in | Status |
| --- | --- | --- |
| Send/Receive server | A folder holding a Mercurial repository. It must be a plain path, because `file://` addresses silently don’t push. | Tried, works |
| FwHeadless | The real `SyncWorker`, with small stand-ins for the Postgres lookups, login check and media | Sync and Send/Receive tried separately, not yet assembled |
| Lexbox | The existing `LocalSync` code, which already serves the same sync routes from a local process | Read in code, not tried |
| FLEx user | A script that edits through liblcm, then uses the same Send/Receive code as FwHeadless | Tried, works |
| FwLite users | FwLiteWeb driven by Playwright, with the real server addresses removed | Not tried |

Real FLEx commits before it pulls, while FwHeadless pulls first, so the simulator must cover both orders.

Three real things are left out and need checking at milestones: FLEx’s own screens, Lexbox’s Postgres code, and the shipped FwHeadless container. The container matters because #2508 came from how the merge tool was packaged.

### Test projects

- **The CI test project with a long history:** the main source for replay.
- **sena-3:** richer data but almost no history. Good for single edits and Send/Receive.
- **To build:** a fully populated project, an untidy one, and one with media. The current ones contain no pictures.
- **To add later:** three to five real projects, kept on your machine.

## Build order

The first three checks must work before any new model feature starts.

1. **Replay**, with the raw FLEx file comparison.
2. **Footprint**, which reuses the same comparison, plus the fully populated and untidy projects.
3. **Upgrade**, with saved projects from real past releases.
4. **FLEx as judge**, starting with the repair tool and recorded FLEx edits.
5. **Simulator**, starting with crashes and real merges, then media, hostile conditions and older app versions. Harmony’s open PR [#116](https://github.com/sillsdev/harmony/pull/116) is a good base for random commit orders.
6. **Fix the open bugs** the checks find. This can start as soon as replay works.
7. **Features, one at a time:** model, then sync, then screens. Screen checks start with the first one.
8. **Exit test**, then a pilot.

### How the work runs

- **Branch:** one long-lived branch on your fork, updated from upstream daily.
- **Data model:** change types and migrations are disposable until release, then collapsed into one clean set. After release they are permanent.
- **Your part:** use the build every day or two, decide what features should do, and approve any exception to a check.
- **Agents:** start with a simple loop. Heavier multi-agent tooling adds speed, not correctness.

### When the checks run

| When | What runs | Target time |
| --- | --- | --- |
| Every change | About 30 commits chosen for variety, plus the main edits | 1–2 minutes |
| Every pull request | Small versions of replay, footprint, upgrade and FLEx as judge | 5–10 minutes |
| Every night | Full history, simulator, random edits, screens, very large project | Under an hour |

These times are estimates based on the runs so far. The pull request set needs no server or Docker, so it should fit the standard repository’s CI on a normal Linux runner. Known open bugs must be fixed or listed as expected failures first, so that it starts green.

### Exit test

- [ ] Projects from old releases upgrade with nothing changed in FLEx
- [ ] Old and new app versions sync together
- [ ] The full nightly run is clean
- [ ] Every recreated past bug still fails the checks
- [ ] The merge scenario passes in the shipped container
- [ ] The existing Lexbox integration tests pass
- [ ] Real FLEx opens the results
- [ ] A pilot on backed-up projects shows no loss

## Risks and gaps

- **Meaning:** if FwLite misreads FLEx, both routes can agree on the wrong answer. The raw file comparison and recorded FLEx edits reduce this but don’t remove it.
- **New kinds of bugs:** the past-bug list proves only that known kinds are caught. Variants and other new features will bring new ones, so random edits and your own use still matter.
- **Unproven results:** 52 of the “should catch” results come from reading, not runs. None of the bugs in syncing between FwLite clients has been run yet, so those come first when the simulator is built.
- **Product fit:** the checks show that data is safe, not that a feature is right.
- **Privacy:** real project data must never reach GitHub or other public places. Anything Claude reads also goes to the AI provider.
- **Needs ordinary tests:** 12 past bugs sit outside these checks. They include edits credited to the wrong user, live updates stopping after sleep, media lost after an iOS update, and server-side checks.

## Appendix: past bugs by area

The 121 bugs fall into five areas. The companion file `past-bugs-vs-checks.md` lists every bug with its issue links and the check that should catch it.

| Area | Bugs | Caught in a real run | Should be caught | Needs an addition | Needs an ordinary test |
| --- | --- | --- | --- | --- | --- |
| FLEx and FwLite sync | 56 | 23 | 26 | 7 | 0 |
| Syncing between FwLite clients | 31 | 0 | 19 | 9 | 3 |
| Screen, search and other | 16 | 0 | 0 | 10 | 6 |
| Media files | 10 | 0 | 0 | 8 | 2 |
| Upgrades and old data | 8 | 0 | 7 | 0 | 1 |
| **Total** | **121** | **23** | **52** | **34** | **12** |

The “Publish In” bug (#1912) is counted under FLEx and FwLite sync, though the upgrade check is what caught it.
