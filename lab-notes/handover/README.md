# Start here: how to review and merge this work

State of December 30, 2026, about 10:30 UTC. Work goes on until January 3, so run the scripts again then (last section).

## What this is

Since December 23, agents have built a lot for FieldWorks Lite on two public forks: 293 pull requests are open, 273 for lexbox and 20 for Harmony. Nothing is merged into the real repositories. No person has reviewed them; the "Review record" in each description says which agents did.

- **#149 holds everything merged.** Use it to try the app and to look up how conflicts were solved. Never merge it.
- **202 lexbox pull requests and 19 for Harmony are to be merged.** The other 72 are experiments (16), replaced (19) or from before this work (37).
- **Harmony goes first.** Lexbox gets it as a package, so its pull requests must be released before the ones that need them.

## The files here

| File | What it is for |
| --- | --- |
| [waves.md](waves.md) | The order of merging: what each wave brings, what to read closely, what to skim, where conflicts are solved |
| [read-first.md](read-first.md) | The 25 pull requests that need a person most |
| [problems.md](problems.md) | What is wrong or misleading, what must go together, and what I would close or correct |
| [pull-requests.md](pull-requests.md) | All of them in one table. `pull-requests.json` has every detail |

## The order in short

1. **Bring the fork's `develop` up to date with the real one.** It is from December 23. Everything here was tried against that, not against today's code.
2. **Wave A:** steadier tests, so that a red run means something.
3. **Release 1, the groundwork.** It rebuilds each project once and prepares it for new kinds of changes. It has to be out, on the server first, before release 2.
4. **Waves B to K,** in any order, whenever somebody has time. They need no release. Only H needs release 1 merged.
5. **Release 2:** links, variants, merging, custom fields, reversal entries (model versions 4 to 6).
6. **Release 3:** reviewed mark, subsenses, default views (model versions 7 to 10).
7. **Last:** the page for adding words and the new button labels. They were built on top of #149.

**From release 2 on, the server always goes first,** a few days before the apps. After release 2 there is no way back to a version before release 1.

## How to merge one

Don't rebase these branches: 110 of them hold merges with conflicts solved by hand, and a rebase drops the solutions. Take the difference as one commit instead:

```bash
# on a new branch from the real develop; BASE is develop of the fork, or the branch it is stacked on
git diff --binary --full-index $(git merge-base fork/BASE fork/BRANCH) fork/BRANCH -- . ':!backend/harmony' ':!backend/Harmony.props' \
  ':!FORK.md' ':!.github/workflows/fork-*' | git apply --3way
```

Then look at waves.md for the conflicts. Wherever it names a commit, `git show COMMIT -- FILE` shows the solution. The final state of a file is the one on `claude/lab-batch25`, which becomes #149 next. #149's own description lists about 300 pairs, also those where git shows no conflict but a test fails. **Search it for the number before you merge.**

## What nobody has tested

FieldWorks itself opening a result, real phones, Safari, a screen reader, Paratext 10, and an old installed app beside the newest one.

## Run it again

```bash
python3 lab-notes/handover/collect.py --work /tmp/handover-work --next claude/lab-batch25   # 2 minutes
python3 lab-notes/handover/rehearse.py --work /tmp/handover-work                            # 6 minutes
```

`--next` is the newest lab branch for #149, or `claude/everything` once that has all of it. New pull requests are named at the end of the first script: add them to `curated.json` with their wave. The scripts need git and `gh` with read access, and push nothing. Then update the numbers in the four texts by hand.
