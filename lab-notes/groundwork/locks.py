# Lists projects that an older FwHeadless can't open, because the newer one was stopped while it migrated them. Only reads. Usage: python3 locks.py <projects folder>
import os, sqlite3, sys
root = sys.argv[1]
projects = hits = 0
for name in sorted(os.listdir(root)):
    database = os.path.join(root, name, "crdt.sqlite")
    if not os.path.isfile(database): continue
    projects += 1
    found = None
    try:
        connection = sqlite3.connect(f"file:{database.replace('%', '%25').replace('?', '%3f').replace('#', '%23')}?mode=ro", uri=True, timeout=60)
        try:
            if connection.execute("SELECT count(*) FROM sqlite_master WHERE name = '__EFMigrationsLock'").fetchone()[0] \
                and connection.execute('SELECT count(*) FROM "__EFMigrationsLock"').fetchone()[0]: found = "LOCKED"
        finally: connection.close()
    except sqlite3.Error as e: found = f"CAN'T BE READ: {e}"
    if found: print(f"{name}: {found}")
    hits += bool(found)
print(f"{projects} projects looked at, {hits} listed")
