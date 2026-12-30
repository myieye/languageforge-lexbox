#!/usr/bin/env python3
"""kill.py <work dir of a cell> <from device> <version> <clean device> <count>: the update killed with SIGKILL at random moments, then opened again"""
from obnlib import *
import random, signal, threading
W, frm, ver, clean, count = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], int(sys.argv[5])
def opening(dev, after=None):
    """after: seconds after the first write to the folder"""
    v = Version(ver); before = os.stat(db(dev)).st_mtime_ns; t = time.time(); v.send('open', dev=dev)
    if after is None:
        r = json.loads(v.p.stdout.readline()); took = time.time() - t; v.stop(); return took, r['error']
    while os.stat(db(dev)).st_mtime_ns == before and not os.path.exists(db(dev) + '-wal') and not os.path.exists(db(dev) + '-journal') and v.p.poll() is None: time.sleep(.001)
    time.sleep(after); done = bool(__import__('select').select([v.p.stdout], [], [], 0)[0])
    v.p.send_signal(signal.SIGKILL); v.p.wait(); return done, None
random.seed(7); T = f'{W}/kill-{frm}-{ver}'
copy(f'{W}/{frm}', T); took, e = opening(T); took0 = took - 2; print('an undisturbed update takes', round(took, 2), 's', e, differ(f'{W}/{clean}', T))
c = sqlite3.connect(db(f'{W}/{frm}')); print('before', c.execute('select count(*) from __EFMigrationsHistory').fetchone(), c.execute('select count(*) from Snapshots').fetchone()); c.close()
bad = 0; halfway = 0
for i in range(count):
    copy(f'{W}/{frm}', T); kills = random.choice((1, 1, 2, 3)); fin = []
    for k in range(kills):
        if os.path.exists(db(T)): fin.append(opening(T, random.uniform(0, took0 * 1.05) / (k + 1))[0])
    c = sqlite3.connect(db(T)); state = [c.execute('select count(*) from __EFMigrationsHistory').fetchone()[0], c.execute('select count(*) from Snapshots').fetchone()[0], c.execute('pragma integrity_check').fetchone()[0]]; c.close()
    took, e = opening(T); d = differ(f'{W}/{clean}', T) if not e else [e[:500]]; halfway += not fin[-1]
    if d: bad += 1
    print(i, 'kills', kills, 'was finished', fin, 'migrations/snapshots left', state, 'then', round(took, 2), 's', d or 'equal', flush=True)
print(f'{count} runs, {halfway} stopped before the end, {bad} wrong')
