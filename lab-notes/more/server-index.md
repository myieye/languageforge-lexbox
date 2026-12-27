# Server index for sync (rank 3, upstream issue 3012), PR 266, branch claude/commits-sync-index, head c04230c84
Ordinary migration in one transaction; the concurrent version is on claude/lab-commits-sync-index-concurrent (03ce4d563).
Raw numbers: sidx/bench1.txt, sidx/ins.txt. Scripts: sidx/gen.sql, bench.py, ins.py, slow.py, wait.py (how long uploads wait).
Fork API green, Devin clean at the head. Containers, data, worktree removed.
## What a reviewer should attack
- lock_timeout 10 s (my addition): DROP INDEX waits for running downloads or a backup, and all syncs queue behind it. With it the migration fails and the init container retries; each retry builds again.
- Command timeout is now unlimited while migrating and seeding.
- A table about 3 times larger on the slow disk would make uploads wait past the server's 30 s; then they fail and are sent again. Production size and disk speed unknown.
- What the client and FwHeadless do after a timeout was read in the code; only the server side (AddCommits) was tried.
- IF NOT EXISTS accepts any valid index of that name, whatever its columns.
- Snapshot edited by hand in EF 10 formatting; the next generated LexData migration will reformat it.
## Found, not changed
- Pods that start together can fail in SeedOAuth (concurrency exception) after migrating, then restart.
- Project page's history list ranks all commits of all projects (measured with an equivalent query).
