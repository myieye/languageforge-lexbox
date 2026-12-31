#!/usr/bin/env python3
"""across.py: FieldWorks and people write between two syncs, FwHeadless is develop's, batch 27's or batch 29's, then the other one takes over. #284 (references that stay) and #391 (texts of a merged word)."""
import matrix as M
from obnlib import *
B, V, VERSION, IDS = M.B, M.V, dict(M.VERSION, new1='new', new2='new'), M.IDS
W = ROOT + '/across'; shutil.rmtree(W, ignore_errors=True); os.makedirs(W); S = 'new2'
DEVS = ['new1', 'mid', 'rel', 'new2']
# (FieldWorks, then (device, edit) before the sync, then FieldWorks and edits before the next sync)
HISTORIES = {
 'main word deleted in FieldWorks': (['delword w7'], [], [], []),
 'main word deleted in FW Lite': ([], [('{d}', 'delword w7')], [], []),
 'main word deleted in FW Lite, then restored': ([], [('{d}', 'delword w7')], [], [('new1', 'restoreword w7')]),
 'main word deleted in FieldWorks, then restored': (['delword w7'], [], [], [('new1', 'restoreword w7')]),
 'main word deleted, comment added to the empty reference, restored': ([], [('{d}', 'delword w7')], ['variantcomment w8'], [('new1', 'restoreword w7')]),
 'main word deleted, the variant gets another one': ([], [('{d}', 'delword w7')], [], [('new1', 'variant w8 w3')]),
 'merged in FieldWorks, note and citation typed there': (['merge w2 w1'], [('{d}', 'note w2'), ('{d}', 'citation w2'), ('{d}', 'litmeaning w2'), ('{d}', 'gloss g2a'), ('{d}', 'newsense w2'), ('{d}', 'newexample g2b')], [], [('mid', 'note w3'), ('new2', 'gloss g2b')]),
 'merged in FieldWorks, both words edited': (['merge w2 w1', 'note w3'], [('{d}', 'note w2'), ('{d}', 'note w1'), ('new2', 'citation w2'), ('new2', 'movesense g2a w3'), ('new2', 'movesense g3a w2')], [], [('new1', 'litmeaning w1')]),
 'meanings merged in FieldWorks, both edited': (['mergesense w2'], [('{d}', 'gloss g2a'), ('{d}', 'definition g2b'), ('new2', 'newexample g2b')], [], [('new1', 'gloss g2a')]),
 'first places on both sides': (['lastfirst w1', 'newfirst w2'], [('{d}', 'between w1 - g1a a1'), ('{d}', 'between w2 g2a g2b a2'), ('new2', 'examplebetween g1a first')], ['newfirst w1', 'lastfirst w2'], [('new2', 'between w1 - g1a a3'), ('mid', 'between w2 - g2a a4')]),
}
# develop can't open a project that a newer one had, so it only comes first, on its own files
SEQ = [('new', 'new'), ('mid', 'new'), ('new', 'mid'), ('rel', 'new'), ('rel', 'rel')]
N = [0]
def objects(dev): return {i: e for i, e in snapshots(dev).items() if not e[1].get('Obj', e[1]).get('DeletedAt')}
def run(name, h, seq, author):
    N[0] += 1; shutil.rmtree(f'{W}/{N[0] - 1}', ignore_errors=True); D = lambda d, n=N[0]: f'{W}/{n}/{d}'; os.makedirs(D('')) # a process remembers what it opened, so never the same path twice
    bad = []; res = []; late = []
    server_load(S, B + '/server-new.copy'); copy(B + ('/fwh-rel' if seq[0] == 'rel' else '/fwh-new'), D('fwh'))
    for d in DEVS: copy(B + '/' + VERSION[d], D(d))
    def sync(n=2):
        for _ in range(n):
            for d in DEVS: V[VERSION[d]]('sync', dev=D(d), server=S)
    def write(fw, edits, r):
        for e in fw:
            try: V['new']('fwedit', dev=D('fwh'), what=e)
            except Error as x: late.append(f'FieldWorks {e}: {str(x).splitlines()[0][:90]}')
        for n, (d, e) in enumerate(edits):
            d = d.format(d=author)
            try: V[VERSION[d]]('edit', dev=D(d), name=e, tag=f'{d}-{r}-{n}', ids=IDS)
            except Error as x: late.append(f'{d} {e}: {str(x).splitlines()[0][:90]}')
        sync(1)
    def headless(v):
        r = V[v]('headless', dev=D('fwh'), project=PROJECT, server=S); V[v]('close', dev=D('fwh'))
        res.append(f'{v} ' + ('refused ' + r['refused'] if 'refused' in r else f'{r["crdt"]}/{r["fwdata"]}')); return r
    try:
        write(h[0], h[1], 1); headless(seq[0]); sync()
        refs = V['new']('fwrefs', dev=D('fwh'))
        res.append('|'); write(h[2], h[3], 2); headless(seq[1]); sync(1); headless('new'); sync(1); last = headless('new'); sync()
        if last.get('crdt') or last.get('fwdata'): bad.append('never quiet')
        for d in DEVS: V[VERSION[d]]('close', dev=D(d))
        V['new']('open', dev=D('rel')); V['new']('close', dev=D('rel'))
        for d in ('mid', 'rel', 'new2', 'fwh'):
            x = differ(D('new1'), D(d), 3)
            if x: bad.append({f'new1 <> {d}': x})
        for v in ('mid', 'new'):
            g = D('regen-' + v); copy(D('new1'), g); V[v]('regen', dev=g); V[v]('close', dev=g); x = differ(D('new1'), g, 3)
            if x: bad.append({f'new1 <> its replay by {v}': x})
    except Error as x: bad.append('FAILED ' + str(x)[:900]); refs = []
    end = V['new']('fwrefs', dev=D('fwh')); typed = json.dumps(end, ensure_ascii=False) + json.dumps([e for e in objects(D('new1')).values()], ensure_ascii=False)
    return ' '.join(res), bad, late, refs, end, typed
if __name__ == '__main__':
    only = [a for a in sys.argv[1:] if not a.startswith('-')]
    for name, h in HISTORIES.items():
        if only and not any(o in name for o in only): continue
        print('==', name, flush=True)
        for author in ('new1', 'mid', 'rel'):
            if '{d}' not in str(h) and author != 'new1': continue
            ends = {}
            for seq in SEQ:
                r, bad, late, refs, end, typed = run(name, h, seq, author)
                words = [f'{author}-1-{n}' for n, (d, e) in enumerate(h[1]) if d == '{d}' and e.split()[0] in M.TEXT]
                key = json.dumps([e for e in end], ensure_ascii=False); ends.setdefault(key, []).append('+'.join(seq))
                print(f'  {author} {"+".join(seq)}: {r}', 'EQUAL' if not bad else 'PROBLEM ' + json.dumps(bad, ensure_ascii=False)[:1200], 'gone: ' + ','.join(w for w in words if w + ' ' not in typed) if words else '', late or '', flush=True)
            for k, who in ends.items(): print('     FieldWorks ends', who, [x for x in json.loads(k) if x.split()[0].rstrip(':') in ('w1', 'w2', 'w3', 'w8', 'w5') and ('variant' in x or 'merg' in name or 'first' in name)])
