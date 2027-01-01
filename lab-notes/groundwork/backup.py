# Streams a tar of all FwHeadless project folders to stdout. Databases are copied with SQLite's own backup, so edits that arrive meanwhile do no harm.
# The last entry is BACKUP_IS_COMPLETE, or BACKUP_LACKS_n_FILES with the files on stderr. With neither, the stream was cut off.
import os, sqlite3, sys, tarfile, tempfile
root = sys.argv[1] if len(sys.argv) > 1 else "/var/lib/fw-headless/projects"
base, missing = os.path.dirname(root.rstrip("/")), 0
out = tarfile.open(fileobj=sys.stdout.buffer, mode="w|")

class Padded:  # a file that shrinks while it's read must not damage everything after it in the tar
    def __init__(self, file): self.file, self.short = file, False
    def read(self, n):
        data = self.file.read(n)
        self.short |= len(data) < n
        return data.ljust(n, b"\0")

def add(path, name):
    if os.path.islink(path) or not os.path.isfile(path): return out.add(path, name, recursive=False)
    with open(path, "rb") as file:
        info, padded = out.gettarinfo(arcname=name, fileobj=file), Padded(file)
        if info.isreg(): out.addfile(info, padded)
        else: out.addfile(info)  # a second name of a file that is already in the tar
        if padded.short: raise OSError("it changed while it was copied")

def add_database(path, name):
    with tempfile.TemporaryDirectory() as folder:
        copy = os.path.join(folder, "copy")
        try: copy_database(path, copy, "ro")
        except sqlite3.OperationalError: copy_database(path, copy, "rw")  # after a kill SQLite has to repair it first
        add(copy, name)

def copy_database(path, copy, mode):
    source, target = sqlite3.connect(f"file:{path.replace('%', '%25').replace('?', '%3f').replace('#', '%23')}?mode={mode}", uri=True, timeout=60), sqlite3.connect(copy)
    try: source.backup(target)
    finally: source.close(); target.close()

for folder, dirs, files in os.walk(root):
    dirs.sort()
    for path in [folder] + [os.path.join(folder, f) for f in sorted(files)] + [os.path.join(folder, d) for d in dirs if os.path.islink(os.path.join(folder, d))]:
        if path.endswith((".sqlite-wal", ".sqlite-shm", ".sqlite-journal")): continue  # they are in the copy of the database
        try: (add_database if path.endswith(".sqlite") else add)(path, os.path.relpath(path, base))
        except (OSError, sqlite3.Error) as e:
            missing += 1
            print(f"NOT IN THE BACKUP: {path}: {e}", file=sys.stderr)
out.addfile(tarfile.TarInfo(f"BACKUP_LACKS_{missing}_FILES" if missing else "BACKUP_IS_COMPLETE"))
out.close()
sys.exit(1 if missing else 0)
