# Which fixes are only in #149, and the row "In the combined branch"

- `rows.py` sets the row "In the combined branch" of every review record from git, and nothing else. Without `--write` it only lists (`rows.tsv`). Run it after each push to `claude/everything`; `L305 H4` limits it to some. It keeps the descriptions as they were in `backup/`.
- `cover.py` lists the commits that only #149 has (`only.txt`, from `git log --no-merges`) with the pull requests that hold most of their lines. `miss.py COMMIT BRANCH` shows the lines that a branch lacks.
- `po.py` joins translation files that conflict in a merge. Run `pnpm i18n:extract` after it.

The paths in them (`/tmp/run/gap`) are of the machine where they ran.
