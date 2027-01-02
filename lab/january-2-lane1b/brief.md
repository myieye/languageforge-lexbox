# Shared rules
- Exported docs: /tmp/g.md (guide; read sections "Ground rules", "What could break", "Reviews"), /tmp/t.md (tracker; search it, don't read it whole). Read the AGENTS.md files of folders you touch.
- export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna . One .NET run at a time, tight filters. Browser tests: run `pnpm install --frozen-lockfile` in `frontend`, then from frontend/viewer `AUTO_START_SERVER=true pnpm run test:ui <file> -g "<name>" --project=chromium --trace off`; own port with FwLite__DevAssetsPort.
- Work only in your own worktree and the branch named in your task. Forks only and they are public: no names, quotes, project codes or real data. Never push to sillsdev, never merge a pull request, never force-push, never weaken a test. Use `gh api` only.
- First a test that fails, then the cure, then show the test fails again without the cure. Smallest cure that is right; "not worth it, because ..." is a valid result.
- Commit messages plain and short, ending with these two lines:
  Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
  Claude-Session: https://claude.ai/code/session_01AM78WFYa7Pn1Efh6zih4YF
- No questions, no calls that need approval, no Claude Docs edits, stop only your own processes by id. Keep outputs small (to a file, read what you need); the quota is nearly used up, so no broad exploration and no subagents. At most about 45 minutes.
- Answer in at most 250 words: result, commits, what really ran, what is uncertain.
