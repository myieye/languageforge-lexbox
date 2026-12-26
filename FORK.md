# The sandbox

This is myieye/languageforge-lexbox, "the sandbox": Tim's staging fork of
sillsdev/languageforge-lexbox. AI agents (Claude, Devin, CodeRabbit) churn on
"sandbox PRs" here so the noise never reaches the real repo. ("Sandbox", not "staging":
the real repo has a staging deploy environment.)
Identify remotes by URL, not name: locally `origin` = sillsdev and `sandbox` = this fork,
but a Claude Code Web session opened on this fork has `origin` = the fork. The fork skills
resolve them by URL.

## Rules

- PRs here target `develop` and are **never merged**. When a PR is polished, its branch is
  pushed to sillsdev and a real PR is opened there ("promote"); the staging PR is closed.
  Branch protection on `develop` blocks accidental merges.
- `develop` here = upstream `develop` plus `[fork-only]` commits. Fork-only commits touch
  **only files that don't exist upstream** (this file, `.github/workflows/fork-*.yaml`,
  `.github/actions/fork-*`, `.github/scripts/fork-*`, `.coderabbit.yaml`, `backend/harmony/`), so syncing from upstream never conflicts. The one
  exception is four lines in `backend/Harmony.props`; see Harmony below.
- **Prefer cutting feature branches from upstream `develop`.** Branches cut from this
  fork's `develop` (natural in a Claude Code Web session opened here) are fine for staging;
  promotion rebases them onto upstream first (`git rebase --onto <sillsdev>/develop
  <fork>/develop` is always clean). Either way, a promoted branch must FAIL
  `git cat-file -e HEAD:FORK.md`.
- Never rebase or force-push this fork's `develop` — it would corrupt the diffs of open
  staging PRs.

## CI

Upstream workflows are disabled through the GitHub API (zero diff, so zero merge conflicts),
not by editing them. Only the `fork-*.yaml` workflows run: the build/test subset of upstream
CI (FwLite, API, UI) on Linux runners, with no publishing, deploys, k8s, or secrets. Two
exceptions: `fork-fwlite-platforms.yaml` also uses Windows and macOS runners, and
`fork-everything.yaml` runs lexbox in a throwaway kind cluster on the runner.

What each one checks (path-filtered, so most PRs run a subset):

- `fork-fwlite.yaml`: FwLiteCore.slnf build + tests; EF-model and generated-TS freshness;
  viewer i18n extraction, Playwright UI tests, vite build; viewer vitest.
- `fork-api.yaml`: LexBoxOnly.slnf build + unit tests (postgres service).
- `fork-ui.yaml`: recursive svelte-check + eslint (frontend AND viewer); frontend vitest.
- `fork-harmony.yaml`: Harmony's own tests and format check, when `backend/harmony/` changes.
- `fork-fwlite-platforms.yaml`: only with the label `ci:fw-lite`. Calls upstream's `fw-lite.yaml` to build and launch
  FW Lite on Windows, Mac, iOS (simulator), Android (emulator) and Linux, unsigned. It takes about an hour and uses
  macOS runners, so add the label only when a change can behave differently per platform, and remove it afterwards.
- `fork-everything.yaml`: on pushes to `claude/everything`, or by hand on any branch. Builds the four server images from
  the branch, deploys them to kind, checks the version each server reports, then runs the FW Lite E2E, server integration,
  hg client (hg 7) and Lexbox Playwright tests. Upstream's `setup-k8s` would test sillsdev's published images instead.

These files exist only on this fork's develop, so from a sillsdev checkout read them with
`git show <fork-remote>/develop:.github/workflows/fork-ui.yaml` (quote the revspec in
PowerShell) — no need to go through the GitHub API.

After a develop sync, workflow files newly added upstream arrive **enabled** — re-disable
everything that isn't `fork-*`:

```bash
gh api repos/myieye/languageforge-lexbox/actions/workflows --paginate \
  -q '.workflows[] | select((.path | startswith(".github/workflows/fork-")) | not) | select(.state == "active") | .id' |
  xargs -I{} gh api -X PUT repos/myieye/languageforge-lexbox/actions/workflows/{}/disable
```

## Harmony

`backend/harmony/` is a copy of Harmony's source (myieye/harmony `main`), and everything here
builds against it instead of the NuGet package. So a branch can hold a Harmony change and the
lexbox code that needs it, and CI tests both. `-p:UseHarmonySource=false` goes back to the package.

Harmony changes still belong in Harmony, so each one also has a pull request on myieye/harmony:

- **Keep Harmony changes in commits of their own**, touching only `backend/harmony/`.
- **Bring a Harmony commit here:** `git fetch https://github.com/myieye/harmony <branch>`, then
  `git cherry-pick -Xsubtree=backend/harmony <commits>`.
- **Take a commit made here to Harmony:** in a harmony checkout,
  `git -C <lexbox> format-patch --stdout --relative=backend/harmony <range> | git am`.
- **Update the copy on `develop`** when Harmony's `main` moves and lexbox takes the new package:
  `git subtree pull --prefix backend/harmony https://github.com/myieye/harmony main`.
- **Don't `git merge` a Harmony branch into a feature branch.** Promotion rebases, which would
  replay those commits at the root of the repo. Merging with `-Xsubtree=backend/harmony` is fine
  on a branch that is never promoted.
- **Promoting:** the real repo has no `backend/harmony/`. Drop those commits, and first get the
  change released from sillsdev/harmony.

## Review loop

1. Push the branch to this fork and open a PR against `develop` here.
2. Run the Devin + CI loop on the staging PR (make-devin-and-ci-green with the PR URL)
   until both are clean at the same HEAD. A check that fails identically on develop itself
   is not the branch's problem: never fix it on the branch, treat it as expected-fail, and
   flag that develop needs its own fix.
3. Only then spend CodeRabbit quota: comment `@coderabbitai review` on the PR
   (auto-review is off via `.coderabbit.yaml` to protect the free-tier quota).
4. Promote: push the branch to sillsdev, open the real PR there, close the staging PR
   with a link.

## Syncing develop

```bash
git fetch origin develop
git push sandbox origin/develop:develop
```

The push fast-forwards only until the next `[fork-only]` commit lands here. After that,
merge instead: check out `sandbox/develop` (detached), `git merge origin/develop`
(clean, except when upstream changes `backend/Harmony.props`: keep both sides), push, then re-disable new
workflows (see CI above). Tim's local `fork-sync` skill does all of this.
