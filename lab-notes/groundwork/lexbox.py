#!/usr/bin/env python3
"""lexbox.py <port> <folder>: Lexbox's CRDT routes for LargeProjectTests, one <folder>/<project id>.jsonl per project.
In a process of its own, so that it doesn't count as memory of FwHeadless."""
import json, os, sys, threading, re, calendar, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
folder, lock, projects = sys.argv[2], threading.Lock(), {}
def when(s):
    m = re.match(r'(\d+-\d+-\d+T\d+:\d+:\d+)(?:\.(\d+))?', s)
    return calendar.timegm(time.strptime(m[1], '%Y-%m-%dT%H:%M:%S')) * 1000 + int(((m[2] or '') + '000')[:3])
def entry(line):
    c = json.loads(line); h = c['hybridDateTime']
    return c['id'], (c['clientId'], when(h['dateTime']), (h['dateTime'][:19], (h['dateTime'][19:].strip('.').split('+')[0].rstrip('Z') + '0' * 9)[:9], h['counter'], c['id']), line)
def load(p):
    if p not in projects:
        path = f'{folder}/{p}.jsonl'
        projects[p] = dict(entry(l) for l in open(path).read().splitlines()) if os.path.exists(path) else {}
    return projects[p]
def state(commits):
    heads = {}
    for client, ms, _, _ in commits.values(): heads[client] = max(ms, heads.get(client, 0))
    return json.dumps({'clientHeads': heads})
class H(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *a): pass
    def answer(self, body):
        b = body.encode(); self.send_response(200); self.send_header('Content-Type', 'application/json'); self.send_header('Content-Length', str(len(b))); self.end_headers(); self.wfile.write(b)
    def body(self):
        if self.headers.get('Transfer-Encoding') != 'chunked': return self.rfile.read(int(self.headers.get('Content-Length', 0)))
        out = b''
        while n := int(self.rfile.readline(), 16): out += self.rfile.read(n); self.rfile.readline()
        self.rfile.readline(); return out
    def do_GET(self):
        m = re.match(r'/api/crdt/([0-9a-f-]+)/get', self.path)
        with lock: self.answer(state(load(m[1])) if m else '{}')
    def do_POST(self):
        data = self.body(); m = re.match(r'/api/crdt/([0-9a-f-]+)/(add|changes)', self.path)
        if not m: return self.answer('{}')
        with lock:
            commits = load(m[1])
            if m[2] == 'add':
                with open(f'{folder}/{m[1]}.jsonl', 'a') as f:
                    for c in json.loads(data):
                        if c['id'] in commits: continue
                        line = json.dumps(c, ensure_ascii=False); f.write(line + '\n'); i, v = entry(line); commits[i] = v
                return self.answer('{}')
            heads = json.loads(data)['clientHeads']
            missing = sorted((v for v in commits.values() if v[1] > heads.get(v[0], -1)), key=lambda v: v[2])
            s = state(commits)
        self.answer('{"missingFromClient":[' + ','.join(v[3] for v in missing) + '],"serverSyncState":' + s + '}')
os.makedirs(folder, exist_ok=True)
ThreadingHTTPServer(('127.0.0.1', int(sys.argv[1])), H).serve_forever()
