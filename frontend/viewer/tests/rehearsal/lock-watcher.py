# Run with sudo on the runner: kills FwHeadless the moment its migration of a project has taken EF's lock. Usage: lock-watcher.py <project folder>
import os, signal, sqlite3, sys, time
found = []
for pid in filter(str.isdigit, os.listdir("/proc")):
    try: command = open(f"/proc/{pid}/cmdline").read().split("\0")
    except OSError: continue
    if os.path.basename(command[0]) == "dotnet" and any(c.endswith("FwHeadless.dll") for c in command): found.append(int(pid))
if len(found) != 1: sys.exit(f"found {len(found)} FwHeadless processes")
pid = found[0]
connection = sqlite3.connect(f"file:/proc/{pid}/root/var/lib/fw-headless/projects/{sys.argv[1]}/crdt.sqlite?mode=ro", uri=True, timeout=5)
print("watching", flush=True)
start = time.time()
while time.time() - start < 180:
    try: locked = connection.execute('SELECT count(*) FROM "__EFMigrationsLock"').fetchone()[0]
    except sqlite3.OperationalError as e:
        if "no such table" not in str(e): raise
        locked = 0
    if locked:
        os.kill(pid, signal.SIGKILL)
        done = connection.execute('SELECT MigrationId FROM "__EFMigrationsHistory" ORDER BY 1 DESC LIMIT 1').fetchone()[0]
        print(f"killed {time.time() - start:.1f} s after the start, the last finished migration is {done}")
        sys.exit()
    time.sleep(0.002)
sys.exit("never saw the lock")
