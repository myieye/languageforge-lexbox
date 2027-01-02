# Start here: how to review and merge this work

State of January 1, 2027, about 21:40 UTC. Work goes on until January 3, so the numbers can still change a little.

## What this is

Since December 23, agents have built a lot for FieldWorks Lite on two public forks: 365 pull requests are open, 344 for lexbox and 21 for Harmony. Nothing is merged into the real repositories. No person has reviewed them; the "Review record" in each description says which agents did.

- **Releases 1 and 2 are ready to review, each as one branch:** `claude/lab-groundwork-together` and `claude/lab-release2-together`. They were tested and rehearsed as a whole.
- **#149 holds everything merged.** Use it to try the app, to cut release 3, and to look up how conflicts were solved. Never merge it.
- **289 pull requests are to be merged,** 269 for lexbox and 20 for Harmony. 58 of the 269 are inside release 1 or 2. The other 75, without #149, are experiments (16), replaced (22) or from before this work (37).
- **Harmony goes first.** Lexbox gets it as a package, so its pull requests must be released before the ones that need them.

## The files here

| File | What it is for |
| --- | --- |
| [upstream.md](upstream.md) | What in the real repository clashes with this work, and what must wait |
| [waves.md](waves.md) | The order of merging: what each part brings, what to read closely, what to skim, where conflicts are solved |
| [read-first.md](read-first.md) | The pull requests that need a person most, by release |
| [problems.md](problems.md) | What is wrong or misleading, what must go together, and what I would close or correct |
| [pull-requests.md](pull-requests.md) | All of them in one table. `pull-requests.json` has every detail |

## The order in short

1. **Look at [upstream.md](upstream.md) before you merge anything.** Three pull requests that are open in the real repository must wait, and one of them can delete a language for everybody. On December 31 the fork's `develop` had everything of the real one. Run `/fork-sync` if something was merged since.
2. **Release today's develop as it is.** It gives the server a version to go back to.
3. **Release 1, the groundwork,** as one patch. It rebuilds each project once and prepares it for new kinds of changes. Server first. The steps are in `lab-notes/groundwork.md` on its branch.
4. **Release 2:** links, variants, merging in FieldWorks projects, custom fields, reversal entries (model versions 4 to 6), as one patch on top. Server first, a few days before the apps. The steps are in `lab-notes/release2/rollout.md` on its branch.
5. **Release 3, in parts.** It is what #149 has beyond release 2, and has no branch yet. **Cut it from #149, not from the pull requests:** merged one after another on top of release 2, 151 of 211 conflict, and in #149 all of that is solved. I would start with the page for adding words, search and restoring, because people will see them most and they store nothing new. Then the reviewed mark, subsenses and default views (model versions 7 to 10).

**From release 2 on, the server always goes first.** After release 2 there is no way back to a version before release 1.

## How to merge

**Releases 1 and 2:** take the difference as one patch. The page of release 1 has the command.

**A single pull request from waves A to M:** don't rebase it. 141 of these branches hold merges with conflicts solved by hand, and a rebase drops the solutions. Take the difference as one commit instead:

```bash
# on a new branch from the real develop, with release 2 in it; BASE is develop of the fork, or the branch it is stacked on
git diff --binary --full-index $(git merge-base fork/BASE fork/BRANCH) fork/BRANCH -- . ':!backend/harmony' ':!backend/Harmony.props' \
  ':!FORK.md' ':!.github/workflows/fork-*' | git apply --3way
```

Then look at waves.md for the conflicts. Wherever it names a commit, `git show COMMIT -- FILE` shows the solution. The final state of a file is the one on `claude/lab-batch42`, which becomes #149 next. #149's own description also lists pairs where git shows no conflict but a test fails. **Search it for the number before you merge.**

## What nobody has tested

FieldWorks itself opening a result, real phones, Safari, the Windows and Mac apps, a screen reader, Paratext 10, and the installed app from December 1 beside the new ones.

## Run it again

```bash
python3 lab-notes/handover/collect.py --work /tmp/handover-work --next claude/lab-batch42   # 2 minutes
python3 lab-notes/handover/rehearse.py --work /tmp/handover-work                            # 6 minutes
```

`--next` is the newest lab branch for #149, or `claude/everything` once that has all of it. New pull requests are named at the end of the first script: add them to `curated.json` with their wave. The scripts need git and `gh` with read access, and push nothing. Then update the numbers in the texts by hand.
