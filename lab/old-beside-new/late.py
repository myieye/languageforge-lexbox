#!/usr/bin/env python3
"""The server is still the released one while new apps write. Then FwHeadless of the released version, of mid and of new on that project."""
import matrix as M, hashlib, uuid
from obnlib import *
made = lambda n: str(uuid.UUID(bytes_le=hashlib.md5(n.encode()).digest()))
B, V, VERSION = M.B, M.V, M.VERSION
L = ROOT + '/late'; shutil.rmtree(L, ignore_errors=True); os.makedirs(L); D = lambda d: f'{L}/{d}'
IDS = dict(M.IDS, **{f'vt:{i}': made('vt') for i in range(3)})
devs = ['new1', 'rel', 'mid', 'new2']
server_load('rel', B + '/server-rel.copy')
for d in devs: V[VERSION[d]]('download', dev=D(d), project=PROJECT, server='rel')
fails = []
def edit(d, e, tag):
    try: V[VERSION[d]]('edit', dev=D(d), name=e, tag=tag, ids=IDS)
    except Error as x: fails.append(f'{d} {e}: {str(x).splitlines()[0][:160]}')
def exchange(who=devs, server='rel'):
    for _ in range(6):
        moved = 0
        for d in who: r = V[VERSION[d]]('sync', dev=D(d), server=server, wire=D(d) + '.wire'); moved += r['down'] + r['up']
        if not moved: return
    print('NEVER QUIET')
new = ['checkedsave w9', 'between w1 g1a g1b n1', 'between w1 g1a new:n1 n2', 'picture g1a p1 - -', 'varianttype', 'variant w1 w2', 'variant w13 w1 g1a', 'reviewed w1', 'reviewed w2', 'subsense g2b g2a', 'subsense g1b g1a', 'view V', 'defaultview V', 'comment Sense g1a', 'wholeword w1', 'wordlist', 'component w1 w13 g13a', 'movesense g5b w6', 'merge w8 w7 g8a g7a', 'merge w0 w9', 'undomerge w0']
for e in new: edit('new1', e, 'new1')
for d, es in ((d, es) for d, es in M.OFFLINE.items() if d in devs):
    for n, e in enumerate(es):
        if 'custom' not in e: edit(d, e, f'{d}-1-{n}')
exchange()
for d, es in ((d, es) for d, es in M.LATER.items() if d in devs):
    for n, e in enumerate(es): edit(d, e, f'{d}-2-{n}')
exchange()
print('refused edits', json.dumps(fails, indent=1))
# as sent, as stored and as received
def wired(dev, part):
    out = {}; dec = json.JSONDecoder()
    for l in open(D(dev) + '.wire'):
        w = json.loads(l); body = w[part]
        if not body or not w['url'].endswith('/add' if part == 'sent' else '/changes'): continue
        j = json.loads(body)
        for c in (j if part == 'sent' else j['missingFromClient']):
            for i, ch in enumerate(c['changeEntities']): out[(c['id'], i)] = json.dumps(ch, ensure_ascii=False)
    return out
sent, got = wired('new1', 'sent'), wired('new2', 'got'); both = sent.keys() & got.keys()
print(len(sent), 'changes sent by new1,', len(both), 'of them received by new2; same bytes', sum(sent[k] == got[k] for k in both), ', same content', sum(json.loads(sent[k]) == json.loads(got[k]) for k in both))
odd = [k for k in both if json.loads(sent[k]) != json.loads(got[k])]
if odd: print('  e.g.', sent[odd[0]][:600], '\n  ', got[odd[0]][:600])
odd = [k for k in both if sent[k] != got[k]]
if odd: print('  other order, e.g.', sent[odd[0]][:300], '\n  ', got[odd[0]][:300])
for d in devs: V[VERSION[d]]('close', dev=D(d))
print('new1 <> new2', differ(D('new1'), D('new2')))
server_save('rel', L + '/server-before.copy')
typed = {t + ' ' for t in [f'{d}-{r}-{n}' for r, s in ((1, M.OFFLINE), (2, M.LATER)) for d, es in s.items() for n, e in enumerate(es)] + ['new1']}
def lost(dev, before):
    """typed texts that were on something alive before and aren't now"""
    live = lambda d: json.dumps([e for t, e in snapshots(d).values() if not e.get('Obj', e).get('DeletedAt')], ensure_ascii=False)
    a, b = live(before), live(dev); return sorted(t for t in typed if t in a and t not in b)
def objects(dev):
    out = {}
    for t, e in snapshots(dev).values():
        if not e.get('Obj', e).get('DeletedAt'): out[t] = out.get(t, 0) + 1
    return out
before = objects(D('new1'))
for label, vers in (('the documented order: new', ['new', 'new']), ('mid, then new', ['mid', 'new', 'new']), ('released, then new', ['rel', 'rel', 'new', 'new'])):
    print('== FwHeadless', label); server_load('rel', L + '/server-before.copy')
    f = D('fwh-' + vers[0]); copy(B + '/fwh-rel', f); copy(D('new1'), D('after-' + vers[0])); copy(D('mid'), D('mid-after-' + vers[0])); res = []
    for ver in vers:
        try: r = V[ver]('headless', dev=f, project=PROJECT, server='rel'); print('  ', ver, r)
        except Error as x: print('  ', ver, 'FAILED', str(x)[:1500])
        V[ver]('close', dev=f)
    V['new']('sync', dev=D('after-' + vers[0]), server='rel'); V['new']('close', dev=D('after-' + vers[0]))
    now = objects(D('after-' + vers[0])); print('   objects', {k: (before.get(k, 0), now.get(k, 0)) for k in before.keys() | now.keys() if before.get(k, 0) != now.get(k, 0)}, 'typed texts gone:', lost(D('after-' + vers[0]), D('new1')))
    print('   device <> FwHeadless', differ(D('after-' + vers[0]), f))
    V['mid']('sync', dev=D('mid-after-' + vers[0]), server='rel'); V['mid']('close', dev=D('mid-after-' + vers[0])); V['new']('open', dev=D('mid-after-' + vers[0])); V['new']('close', dev=D('mid-after-' + vers[0]))
    print('   device <> mid updated', differ(D('after-' + vers[0]), D('mid-after-' + vers[0])))
    changed = differ(D('new1'), D('after-' + vers[0]), 400); open(L + f'/changed-by-{vers[0]}.txt', 'w').write('\n'.join(changed))
