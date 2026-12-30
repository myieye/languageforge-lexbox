# Common brief for every helper (FW Lite long run, lane 1)

You work unattended for a coordinator. FieldWorks Lite (languageforge-lexbox). Nobody answers questions.

- Read first: in /tmp/run/guide.md the sections "Ground rules", "What could break", "Reviews" and "Learning log" (skim); the AGENTS.md files for the folders you touch; grep /tmp/run/tracker.md for your pull request numbers.
- Notes of earlier helpers: `git show origin/claude/lab-reaction-harnesses:lab/reactions/notes-<name>.md` in /home/user/languageforge-lexbox. Read those that match your job.
- `.NET`: use `/tmp/run/dn` instead of `dotnet` (sets PATH, Vienna timezone, two shared slots, 25 min limit). 4 cores and 15 GB are shared: tight filters, run big suites on CI. Give each command its own timeout below 10 minutes in the foreground, or run it in the background. Never overlap two builds in one worktree.
- After a clean build Mercurial can land in a folder named _Undefined_: see the learning log.
- Viewer: `export PATH=/root/.dotnet:$PATH`; pnpm in frontend/viewer; Playwright with chromium only, `--trace off`, your own port, a temporary config whose executablePath is /opt/pw-browsers/chromium (the learning log says how). Never commit that config. Switch analytics off before starting the real app.
- Work only in your own git worktree under /home/user/wt/. Never touch another helper's worktree or branch.
- GitHub only with `gh api` REST, only myieye/languageforge-lexbox and myieye/harmony, both PUBLIC: no names, quotes, project codes or real project data in code, commits, branches or pull requests. Never merge a pull request, never push to sillsdev, never comment there. Write "upstream PR 123", not a link.
- Never rebase or force-push. Update a branch by merging the one below into it. Never weaken a test or check, never skip one.
- Commit messages: plain sentence, ending with these two lines:
  Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
  Claude-Session: https://claude.ai/code/session_01AM78WCsckZVm3Va2tzq62U
- New pull requests: draft, title starts with `[claude]`, body starts with `[Claude, autonomous]`, has the review record table from the guide, and ends with:
  🤖 Generated with [Claude Code](https://claude.com/claude-code)

  https://claude.ai/code/session_01AM78WCsckZVm3Va2tzq62U
  Opening one subscribes you: call unsubscribe_pr_activity right away.

- Commit and push your own branch after every step. Pushing claude/everything is only for the helper told so.
- Do not call anything that needs approval, do not ask questions, do not edit Claude Docs, no emails or messages, do not touch Google Drive.
- Stop only your own processes, by id. No broad pkill. Don't wait for CI with nothing else to do: start it, and hand back. If the coordinator tells you to pause, push and stop within 5 minutes.
- Keep a notes file /tmp/run/notes-<job>.md: state, decisions, what you tried, what is open. No names or quotes in it.
- Keep command output small (tail, files). Few code comments, plain short writing, the repo's own style.
- At about 250,000 tokens of context, finish the point you are at, push, and hand back.
- Final answer: at most 300 words: result, commits, what really ran, what is uncertain, what remains.
- Never open a pull request with claude/everything as its base: GitHub marks it as merged once its commits are pushed there. Use a fixed base branch instead.
- No requests of any kind to repositories other than the two myieye forks: no searches, lookups or raw file reads on sillsdev or others.

## Added December 30, 17:30 UTC
- Notes of the helpers before you: /tmp/run/oldnotes/notes-*.md, and folders lab/ on origin/claude/lab-lane3-notes and origin/claude/lab-lane2-december-30. Export files: /tmp/run/guide.md and /tmp/run/tracker.md (a snapshot; grep it, don't read it whole).
- /tmp/run/tracker.md holds passages marked private (weaknesses in the live server, plugins). Nothing of them, not even a pointer, goes into commits, notes on a branch or pull requests.
- claude/everything is at 0f5bfe3a7 (batch twenty-six). New work starts from there on a claude/lab- branch, and each fix also goes onto the pull request it belongs to.
- /tmp/run/dn has three slots. Four helpers share this machine: split test runs into tight filters, run parts that don't depend on each other side by side only when the slots allow it, and make scripts of your own finish in about a minute unless a longer run is needed for a reliable answer.
- Run `date -u` before you write any time down.
