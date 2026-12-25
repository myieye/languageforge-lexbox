# Tryout harness (throwaway, never merge)

Uses the combined app the way a person would, and runs the real FieldWorks sync beside it without a Lexbox server.

- `Program.cs`: makes projects and runs sync rounds with `CrdtFwdataProjectSyncService`. Media use a stand-in for the server's file table.
- `scripts/`: `newfarm.sh <name>` makes a project pair, `round.sh <name>` syncs it, `app.sh` starts the app, `fwdiff.py` compares two .fwdata files. Paths in them point at the machine they were written on: change them first.
- `frontend/viewer/tryout/`: Playwright scripts for the scenarios, run with node.

Only generated projects and sena-3. Switch analytics off before starting the app.
