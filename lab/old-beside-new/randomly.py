#!/usr/bin/env python3
"""randomly.py <first seed> <count>: random edits, exchanges, updates in place and syncs with FieldWorks, over released, mid and new. In the end everybody is new."""
import matrix as M, random
from obnlib import *
B, V, IDS = M.B, M.V, M.IDS
SERVER = 'new3'
def history(seed):
    R = random.Random(seed); W = f'{ROOT}/random/{seed}'; shutil.rmtree(W, ignore_errors=True); os.makedirs(W); log = open(W + '/log.txt', 'w')
    D = lambda d: f'{W}/{d}'; ver = {'rel': 'rel', 'rel2': 'rel', 'mid': 'mid', 'new1': 'new', 'new2': 'new'}; bad = []
    server_load(SERVER, B + '/server-new.copy'); copy(B + '/fwh-new', D('fwh'))
    for d, v in ver.items(): V[v]('download', dev=D(d), project=PROJECT, server=SERVER)
    w = lambda: f'w{R.randrange(8)}'
    def g(): return f'g{R.randrange(8)}{R.choice("ab")}'
    def edit(new, newest=False):
        s, x, y = g(), w(), w()
        old = [f'note {x}', f'citation {x}', f'litmeaning {x}', f'lexeme {x}', f'gloss {s}', f'definition {s}', f'example {s}', f'newexample {s}', f'newsense {x}', f'newword n{R.randrange(99)}', f'delword {x}', f'delsense {s}', f'movesense {s} {x}', f'movesense {s} {x}', f'reorder {x}', f'pos {s} pos:{R.choice(["ObnVerb", "ObnNoun", "Adverb"])}', f'domain {s} dom:{R.randrange(5)}', f'component {x} {y}', f'component {x} w{s[1:-1]} {s}', f'component {x} w{s[1:-1]} {s}', f'delcomponent w4 {x}', f'comment Entry {x}', f'comment Sense {s}', 'posname pos:ObnNoun', 'view V', 'viewname V']
        if not new or R.random() < .4: return R.choice(old)
        t = g()
        return R.choice([f'variant {x} {y}', f'variant {x} w{s[1:-1]} {s}', f'editvariant {x}', f'delvariant {x}', 'varianttype', 'varianttypename vt:0', f'merge {x} {y}', f'merge {x} {y}', f'merge {x} {y} g{x[1:]}a g{y[1:]}a', f'undomerge {x}', f'undomerge {x}', f'customtext {x} {s}', f'customexample {s}', 'editfield cf:Elder', f'reviewed {x}', f'unreviewed {x}', f'subsense {s} {t}', f'subsense {s}', 'readonlyview V', 'defaultview V', 'defaultview none', f'wholeword {x}', 'wordlist', f'between {x} {s} {t} n{R.randrange(99)}', f'between {x} - {s} n{R.randrange(99)}', f'picture {s} p{R.randrange(4)} - -', f'picture {s} p{R.randrange(9)} new:p{R.randrange(4)} new:p{R.randrange(4)}', f'movepicture {s} p{R.randrange(4)} new:p{R.randrange(4)} -', f'examplebetween {s} first', f'restoreword {x}', f'restoreword {x}'] + ([f'checkedsave {x}'] * 3 if newest else []))
    def fw():
        x, y = w(), w()
        return R.choice([f'merge {x} {y}', f'mergesense {x}', f'subsense {x}', f'note {x}', f'delword {x}', f'newfirst {x}', f'lastfirst {x}', f'variant {x} {y}', 'delword w7', 'variantcomment w8'])
    def sync(d): V[ver[d]]('sync', dev=D(d), server=SERVER)
    def headless(): r = V['new']('headless', dev=D('fwh'), project=PROJECT, server=SERVER); log.write(f'fwh {r}\n'); return r
    try:
        for n in range(60):
            k = R.random(); d = R.choice(list(ver))
            if k < .72:
                e = edit(ver[d] != 'rel', ver[d] == 'new'); log.write(f'{d} ({ver[d]}) {e}'); log.flush()
                try: V[ver[d]]('edit', dev=D(d), name=e, tag=f'{d}-{n}', ids=IDS); log.write('\n')
                except Error as x: log.write(f' -- {str(x).splitlines()[0][:150]}\n')
            elif k < .92: log.write(f'{d} syncs\n'); sync(d)
            elif k < .96:
                up = {'rel': R.choice(('mid', 'new')), 'mid': 'new'}.get(ver[d])
                if up: V[ver[d]]('close', dev=D(d)); ver[d] = up; log.write(f'{d} updated to {up}\n')
            else:
                e = fw(); log.write(f'FieldWorks {e}'); V['new']('close', dev=D('fwh'))
                try: V['new']('fwedit', dev=D('fwh'), what=e); log.write('\n')
                except Error as x: log.write(f' -- {str(x).splitlines()[0][:150]}\n')
                headless()
        for _ in range(2):
            for d in ver: sync(d)
        r = [headless() for _ in range(3)]
        if r[-1]['crdt'] or r[-1]['fwdata']: bad.append(f'sync with FieldWorks never quiet {r}')
        elif r[1]['crdt'] or r[1]['fwdata']: bad.append(f'(the second sync still changed {r[1]["crdt"]}/{r[1]["fwdata"]})')
        for d in ver: sync(d); V[ver[d]]('close', dev=D(d))
        V['new']('close', dev=D('fwh'))
        for d in ver:
            if ver[d] != 'new': V['new']('open', dev=D(d)); V['new']('close', dev=D(d))
        for d in ('rel', 'rel2', 'mid', 'new1', 'fwh'):
            x = differ(D('new2'), D(d))
            if x: bad.append({f'new2 <> {d}': x})
        for d in ('new2', 'rel'):
            copy(D(d), D(d + '-regen')); V['new']('regen', dev=D(d + '-regen')); V['new']('close', dev=D(d + '-regen')); x = differ(D(d), D(d + '-regen'))
            if x: bad.append({f'{d} <> its replay': x})
    except Error as x: bad.append('FAILED ' + str(x)[:1500])
    log.write(json.dumps(bad, indent=1)); log.close()
    if not bad:
        for d in os.listdir(W):
            if d != 'log.txt': shutil.rmtree(W + '/' + d) if os.path.isdir(W + '/' + d) else None
    print(seed, 'equal' if not bad else json.dumps(bad, ensure_ascii=False)[:1500], flush=True)
for s in range(int(sys.argv[1]), int(sys.argv[1]) + int(sys.argv[2])): history(s)
