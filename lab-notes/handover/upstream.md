# How this fits the real repository

State of January 2, 2027. "Upstream 3204" means a pull request in sillsdev, L and H are the two forks. An agent compared everything with git on December 31. On that day sillsdev's `develop` had nothing that the fork lacks, and both releases and #149 merged onto it without a conflict. **Look again before you start:** run `/fork-sync` if something was merged since.

## Don't merge these before release 1

| Upstream | Why |
| --- | --- |
| 3204, hidden writing systems | It takes model version 3, which release 1 also uses. And it passes over a writing system that can't be loaded, and then **deletes it for everybody**. L200 stops the sync instead, so L200 has to be in first |
| 3091, abbreviations of parts of speech | It takes model version 3 too |
| 3237, component meanings | Leave out its change to `AddEntryComponentChange.NewEntity` and the test for it. Release 1 replays all history, and that change can then drop a link whose meaning had moved, in FieldWorks too. The rest is fine |

Don't open real projects with a build of 3204 or 3091 either. FW Lite would stay on old data without saying so, and the server would refuse the project.

## The order

1. **L160,** four lines, at any time. Without it, FW Lite gets no live updates: seen with develop's code in the test cluster, and probably true in production.
2. **Harmony,** as the page of release 1 says, then a new package.
3. **Release 1** as one patch, with the new package number.
4. **L200,** then 3204 as model version 4, then 3091 with the next free number. Each that goes in before release 2 moves release 2's numbers up. Otherwise let both wait until after it.
5. **Release 2,** then the rest.

**L200 on top of release 1 is ready** on `claude/lab-release1-then-200`. L200 alone conflicts with release 1 in five files. They are solved there as in #149. Take the difference to `claude/lab-groundwork-together`.

Fork FwLite (53284132215) and Fork API (53284130131) are green there, and a second agent read the merge and found no fault that only the combination has. It wasn't rehearsed in kind. Three rare faults are older than the merge and not cured:

- **Release 1:** if a merge fails before FieldWorks' file is saved, a changed setting of a writing system, such as its abbreviation, is written all the same. The next sync can take it for an edit from FieldWorks and put it over a newer one from FW Lite. No screen of FW Lite edits these settings yet.
- **L200:** if the very first import stops halfway, and somebody then replaces an old code in FieldWorks (`es-Latn` by `es`), every later sync stops with a message about the two codes. Nothing is lost.
- **L200:** if FieldWorks changes the sorting rules of a writing system and then deletes it, FW Lite's older rules can come back. Probably only in the sync on the command line.

## Tried with Harmony as a package

The forks build against Harmony's source, and the real repository takes a package. On January 2 both releases were built the real way for the first time: `backend/harmony` removed, and its three packages taken from a local folder. FwHeadless, LexBoxApi, FwLiteWeb and two test projects compile, and the tests of LcmCrdt about migrations, model versions, snapshots, stored changes and forks pass: 311 for release 1, 516 for release 2. Not tried this way: the desktop and phone apps, the Docker images, the other tests, and the packages that Harmony's own release will make.

## Your other open pull requests

- **Replaced by the fork's version:** 3249 by L124, 3186 by L125, 3250 by L126, 3251 by L127, 3047 by L198. Take whole files from #149, never single hunks: git brings old code back without showing a conflict. Don't bring in 3186's migration.
- **3011, separate writing system stores:** in `FwHeadlessKernel.cs` keep both settings, but decide before `SharedWritingSystemStore.Register()`. Otherwise FwHeadless fails at every project.
- **2716, a limit on Send/Receives at once:** it answers 503, which old clients seem to take for a finished clone of an empty project. Read only in their code.
- **Harmony 197 loses references without a word** together with H14, which is in release 1. Let it wait. **Harmony 193** only after release 1, because no project could sync on today's develop.
- **Search migrations** have other ids on their own branches (L125) than in #149. If both reach one project, it no longer opens. The ids of #149 count.

All but the two parts about L200 and the package come from that comparison. Nothing in them was compiled.
