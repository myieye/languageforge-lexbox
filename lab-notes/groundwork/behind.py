# Lists projects whose next sync could write FieldWorks' values over newer edits in FW Lite. Only reads. Usage: python3 behind.py <projects folder>
import datetime, os, sqlite3, sys
root = sys.argv[1]
projects = hits = 0
for name in sorted(os.listdir(root)):
    folder = os.path.join(root, name)
    snapshot, database = os.path.join(folder, "fw_snapshot.json"), os.path.join(folder, "crdt.sqlite")
    if not os.path.isfile(snapshot) or not os.path.isfile(database): continue
    projects += 1
    found = []
    if not os.path.isfile(os.path.join(folder, "fw", "fw.fwdata")): found.append("RESET: it has no FieldWorks project, but it was synced before")
    try:
        connection = sqlite3.connect(f"file:{database.replace('%', '%25').replace('?', '%3f').replace('#', '%23')}?mode=ro", uri=True, timeout=60)
        try: merged = connection.execute("SELECT max(DateTime) FROM Commits WHERE json_extract(Metadata, '$.AuthorName') = 'FieldWorks'").fetchone()[0]
        finally: connection.close()
        taken = datetime.datetime.fromtimestamp(os.path.getmtime(snapshot), datetime.timezone.utc)
        if merged and datetime.datetime.fromisoformat(merged[:19]).replace(tzinfo=datetime.timezone.utc) > taken + datetime.timedelta(minutes=10):
            found.append(f"UNFINISHED MERGE: merged {merged[:16]}, but the snapshot is from {taken:%Y-%m-%d %H:%M}")
    except sqlite3.Error as e: found.append(f"CAN'T BE READ: {e}")
    for line in found: print(f"{name}: {line}")
    hits += bool(found)
print(f"{projects} synced projects looked at, {hits} listed")
