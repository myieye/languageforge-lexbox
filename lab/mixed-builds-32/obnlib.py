import json, os, shutil, sqlite3, subprocess, sys, urllib.request, time
ROOT = '/tmp/run/m32/work'
PROJECT = '762b50e8-2e09-4ed4-a48d-775e1ada78e8'
SERVERS = {'rel': ('http://localhost:5611', 'lexbox_rel'), 'new': ('http://localhost:5612', 'lexbox_new'), 'new2': ('http://localhost:5613', 'lexbox_new2'), 'new3': ('http://localhost:5614', 'lexbox_new3')}
ENV = dict(os.environ, PATH='/root/.dotnet:' + os.environ['PATH'], DOTNET_ROOT='/root/.dotnet', TZ='Europe/Vienna')
cookies = {}
def cookie(server):
    if server not in cookies:
        r = urllib.request.Request(SERVERS[server][0] + '/api/login', json.dumps(dict(password='pass', emailOrUsername='admin', preHashedPassword=False)).encode(), {'content-type': 'application/json'})
        cookies[server] = urllib.request.urlopen(r).headers['Set-Cookie'].split(';')[0]
    return cookies[server]
TIMES = {}
class Error(Exception): pass
class Version:
    """One version's libraries, as a process"""
    def __init__(self, name):
        self.name = name
        self.start()
    def start(self):
        self.p = subprocess.Popen(['dotnet', f'{os.environ.get("BIN", "/tmp/run/m32/bin")}/{self.name.split('+')[0]}/OldBesideNew.dll'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=open(f'/tmp/run/m32/{self.name}.err', 'a'), env=dict(ENV, OBN_REPEAT='1' if '+' in self.name else '0'), text=True)
    def send(self, op, **kw):
        self.p.stdin.write(json.dumps(dict(op=op, **kw)) + '\n'); self.p.stdin.flush()
    def __call__(self, op, **kw):
        if kw.get('server'): kw.update(cookie=cookie(kw['server']), server=SERVERS[kw['server']][0])
        t = time.time(); self.send(op, **kw); line = self.p.stdout.readline(); k = self.name + ' ' + op; TIMES[k] = (TIMES.get(k, (0, 0))[0] + 1, TIMES.get(k, (0, 0))[1] + time.time() - t)
        if not line: raise Error('process ended')
        r = json.loads(line); self.logs = r['logs']
        if r['error']: raise Error(r['error'])
        return r['result']
    def stop(self): self.p.stdin.close(); self.p.wait(20)
def psql(db, sql):
    return subprocess.run(['psql', '-h', 'localhost', '-p', '5491', '-U', 'postgres', '-v', 'ON_ERROR_STOP=1', '-At', db], input=sql, capture_output=True, text=True, check=True).stdout
def server_save(server, path): psql(SERVERS[server][1], f"\\copy \"CrdtCommits\" to '{path}'")
def server_load(server, path): psql(SERVERS[server][1], f"delete from \"CrdtCommits\";\n\\copy \"CrdtCommits\" from '{path}'")
def server_changes(server):
    return {tuple(l.split('|', 1))[0]: json.loads(l.split('|', 1)[1]) for l in psql(SERVERS[server][1], 'select "Id", "ChangeEntities" from "CrdtCommits"').splitlines()}
import re
# a device keeps ticks of 100 ns for its own commits, the server stores microseconds. The newest version cuts them itself
TICKS = re.compile(r'(\d\d:\d\d:\d\d\.\d{1,6})\d*')
def micro(s): return TICKS.sub(lambda m: m[1].rstrip('0').rstrip('.'), s)
def deep(p, q, path=''):
    if isinstance(p, dict) and isinstance(q, dict):
        for k in sorted(p.keys() | q.keys()):
            if p.get(k) != q.get(k): yield from deep(p.get(k), q.get(k), path + '.' + k)
    else: yield f'{path}: {json.dumps(p, ensure_ascii=False)[:200]} <> {json.dumps(q, ensure_ascii=False)[:200]}'
def db(dev): return f'{dev}/shared.sqlite'
def copy(a, b):
    shutil.rmtree(b, ignore_errors=True); shutil.copytree(a, b)
LATEST = '''select EntityId, TypeName, Entity from (select s.*, row_number() over (partition by EntityId order by c.DateTime desc, c.Counter desc, c.Id desc) n
  from Snapshots s join Commits c on c.Id = s.CommitId) where n = 1'''
def snapshots(dev):
    c = sqlite3.connect(db(dev)); return {i.lower(): (t, json.loads(micro(e))) for i, t, e in c.execute(LATEST)}
HARMONY = ('Commits', 'Snapshots', 'ChangeEntities', '__EF', 'sqlite_', 'EntrySearchRecord', 'ProjectData', 'LocalResource', 'LocalState', 'Unread', 'Local', 'HarmonyLocal', 'ModelVersion')
def tables(dev):
    c = sqlite3.connect(db(dev)); out = {}
    for t, in c.execute("select name from sqlite_master where type='table'").fetchall():
        if t.startswith(HARMONY): continue
        try: rows = c.execute(f'select * from "{t}"').fetchall()
        except sqlite3.OperationalError: continue
        names = [d[0] for d in c.execute(f'select * from "{t}" limit 0').description]
        keep = [i for i, n in enumerate(names) if n != 'SnapshotId']
        out[t] = sorted(tuple(str(norm(r[i])) for i in keep) for r in rows)
    return out
def norm(v):
    if isinstance(v, str) and v[:1] in '{[':
        try: return json.dumps(json.loads(micro(v)), sort_keys=True)
        except ValueError: pass
    return micro(v) if isinstance(v, str) else v
def changes(dev):
    c = sqlite3.connect(db(dev)); cols = [d[1] for d in c.execute('pragma table_info(ChangeEntities)')]
    return {(a.lower(), b): x for a, b, x in c.execute('select CommitId, "Index", Change from ChangeEntities')}
def differ(a, b, limit=6):
    """whole projects: the latest snapshot of every object, and every row of the tables that the app reads"""
    out = []; x, y = snapshots(a), snapshots(b)
    for i in sorted(x.keys() | y.keys()):
        if i not in x or i not in y: out.append(f'{i} {(x.get(i) or y.get(i))[0]} only in {"first" if i in x else "second"}')
        elif x[i] != y[i]:
            out.append(f'{i} {x[i][0]} ' + '; '.join(deep(x[i][1], y[i][1])))
    s, t = tables(a), tables(b)
    for n in sorted(s.keys() | t.keys()):
        if s.get(n) != t.get(n):
            l, r = set(s.get(n, [])), set(t.get(n, [])); out.append(f'table {n}: {len(l - r)} rows only in first, {len(r - l)} only in second, e.g. {str(next(iter(l - r), None))[:200]} <> {str(next(iter(r - l), None))[:200]}')
    return out[:limit] + ([f'... {len(out)} in all'] if len(out) > limit else [])
