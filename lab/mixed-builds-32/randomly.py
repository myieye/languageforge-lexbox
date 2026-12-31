#!/usr/bin/env python3
"""randomly.py <first seed> <count>: random edits, exchanges, updates in place and syncs with FieldWorks over released, middle and new; at the end, every typed text is looked for"""
import random, sys, uuid, hashlib
from obnlib import *
B = ROOT + '/base'; IDS = json.load(open(B + '/ids.json')); IDS['vt:own'] = str(uuid.UUID(bytes_le=hashlib.md5(b'vt').digest()))
HL = os.environ.get('SRV', 'new'); SERVER = os.environ.get('SV') or ('new2' if '+' in HL else 'new'); STEPS = int(os.environ.get('STEPS', 60)); MERGES = os.environ.get('MERGES', '1') == '1'
V = {n: Version(n) for n in {'rel', 'mid', 'new', HL}}
TEXT = {'note', 'gloss', 'definition', 'litmeaning', 'citation', 'example', 'newexample', 'newsense', 'newword', 'lexeme', 'comment', 'customtext', 'translation', 'newpicture', 'caption'}
MADE = {'newexample', 'newsense', 'newword', 'comment', 'newpicture'} # nobody can overwrite these by an edit of the same field here
def history(seed):
    R = random.Random(seed); W = f'{ROOT}/random{HL}/{seed}'; shutil.rmtree(W, ignore_errors=True); os.makedirs(W); log = open(W + '/log.txt', 'w')
    D = lambda d: f'{W}/{d}'; ver = {'rel': 'rel', 'rel2': 'rel', 'mid': 'mid', 'new1': 'new', 'new2': 'new'}; bad = []; texts = {}; steps = []
    server_load(SERVER, B + '/server-new.copy'); copy(B + '/fwh-new', D('fwh'))
    for d, v in ver.items(): copy(f'{B}/dev/{d}', D(d))
    w = lambda: f'w{R.randrange(6)}'
    def g(): return f'g{R.randrange(6)}{R.choice("ab")}'
    def x(): return f'x{R.randrange(6)}{R.choice("ab")}'
    def pic(): return f'pic:g{R.randrange(1, 4)}a'
    def edit(new):
        s, a, b = g(), w(), w()
        old = [f'note {a}', f'citation {a}', f'litmeaning {a}', f'gloss {s}', f'definition {s}', f'example {s}', f'translation {x()}', f'newexample {s}', f'newexample {s}', f'newsense {a}', f'newsense {a}', f'newword n{R.randrange(99)}', f'delword {a}', f'delsense {s}', f'delsense {s}', f'delexample {x()}', f'delexample {x()}', f'movesense {s} {a}', f'reorder {a}', f'pos {s} pos:{R.choice(["ObnVerb", "ObnNoun", "Adverb"])}', f'domain {s} dom:{R.randrange(5)}', f'component {a} {b}', f'component {a} w{s[1:-1]} {s}', f'delcomponent w4 {a}', f'comment Entry {a}', f'comment Sense {s}', f'newpicture {s}', f'caption {pic()}', f'delpicture {pic()}']
        r = R.random()
        if not new or r < .3: return R.choice(old)
        if r < .7: return R.choice([f'restore {a}', f'restore {a}', f'restorepart {s}', f'restorepart {s}', f'restorepart {s}', f'restorepart {x()}', f'restorepart {x()}'])
        t = g(); m = [f'merge {a} {b}', f'merge {a} {b} g{a[1:]}a g{b[1:]}a', f'undomerge {a}'] if MERGES else []
        return R.choice([f'variant {a} {b}', f'delvariant {a}', *m, f'customtext {a} {s}', f'reviewed {a}', f'reviewed {a}', f'unreviewed {a}', f'subsense {s} {t}', f'subsense {s}', f'wholeword {a}'])
    def fw():
        a, b, s, t = w(), w(), g(), g(); m = [f'merge {a} {b}', f'mergesense {s} {t}'] if MERGES else []
        return R.choice([*m, f'subsense {s} {t}', f'subsense {s} {t}', f'firstsubsense {s} {t}', f'topsense {s}', f'firstsense {s}', f'movesense {s} {a}', f'newsub {s}', f'note {a}', f'gloss {s}', f'delsense {s}', f'delexample {x()}', f'delword {a}', f'newpicture {s}', f'caption {pic()}'])
    fw0 = fw
    def fw():
        while True:
            e = fw0()
            if not os.environ.get('NOSAME') or e.split()[0] not in ('topsense', 'firstsense', 'movesense', 'subsense', 'firstsubsense') or (e.split()[0] in ('subsense', 'firstsubsense') and R.random() < .5 and e.split()[1][1] != e.split()[2][1]): return e
    def sync(d): V[ver[d]]('sync', dev=D(d), server=SERVER)
    def headless(): r = V[HL]('headless', dev=D('fwh'), project=PROJECT, server=SERVER); log.write(f'fwh {r["crdt"]}/{r["fwdata"]}\n' if 'crdt' in r else f'{r}\n'); return r
    def do(d, e, n):
        tag = f'{d}-{n}'; log.write(f'{n} {d} ({ver.get(d, "FieldWorks")}) {e}'); log.flush()
        try:
            if d == 'fw': V[HL]('close', dev=D('fwh')); V[HL]('fwedit', dev=D('fwh'), what=e, ids=IDS, tag=tag)
            else: V[ver[d]]('edit', dev=D(d), name=e, tag=tag, ids=IDS)
            log.write('\n'); steps.append((n, d, e))
            if e.split()[0] in TEXT: texts[tag] = e
            return True
        except Error as z: log.write(f' -- {str(z).splitlines()[0][:150]}\n')
    try:
        for n in range(STEPS):
            k = R.random(); d = R.choice(list(ver))
            if k < .70: do(d, edit(ver[d] == 'new'), n)
            elif k < .88: log.write(f'{d} syncs\n'); sync(d)
            elif k < .91:
                up = {'rel': R.choice(('mid', 'new')), 'mid': 'new'}.get(ver[d])
                if up: V[ver[d]]('close', dev=D(d)); ver[d] = up; log.write(f'{d} updated to {up}\n')
            else: do('fw', fw(), n); headless()
        for _ in range(3):
            for d in ver: sync(d)
        r = [headless() for _ in range(3)]
        if any('refused' in q for q in r): bad.append(f'refused {r}')
        elif r[-1]['crdt'] or r[-1]['fwdata']: bad.append(f'sync with FieldWorks never quiet {[(q["crdt"], q["fwdata"]) for q in r]}')
        elif r[1]['crdt'] or r[1]['fwdata']: bad.append(f'(the second sync still changed {r[1]["crdt"]}/{r[1]["fwdata"]})')
        for _ in range(2):
            for d in ver: sync(d)
        fwtext = json.dumps(V[HL]('fwread', dev=D('fwh')), ensure_ascii=False)
        for d in ver: V[ver[d]]('close', dev=D(d))
        V[HL]('close', dev=D('fwh'))
        for d in ver:
            if ver[d] != 'new': V['new']('open', dev=D(d)); V['new']('close', dev=D(d))
        V['new']('download', dev=D('fresh'), project=PROJECT, server=SERVER); V['new']('close', dev=D('fresh'))
        for d in ('rel', 'rel2', 'mid', 'new1', 'new2', 'fwh'):
            z = differ(D('fresh'), D(d))
            if z: bad.append({f'fresh <> {d}': z})
        copy(D('fresh'), D('regen')); V['new']('regen', dev=D('regen')); V['new']('close', dev=D('regen')); z = differ(D('fresh'), D('regen'))
        if z: bad.append({'<> its replay': z})
        snaps = {i: e.get('Obj', e) for i, (t, e) in snapshots(D('fresh')).items()}
        live = json.dumps([e for e in snaps.values() if not e.get('DeletedAt')], ensure_ascii=False); every = json.dumps(list(snaps.values()), ensure_ascii=False)
        gone = [f'{t}: {e}' + (' (on something deleted)' if t + ' ' in every else ' (nowhere)') for t, e in texts.items() if t + ' ' not in live]
        log.write('not shown: ' + '; '.join(gone) + '\n')
        nowhere = [q for q in gone if q.endswith('(nowhere)') and q.split(': ')[1].split()[0] in MADE]
        if nowhere: bad.append({'made but nowhere': nowhere})
        fwgone = [f'{t}: {e}' for t, e in texts.items() if t + ' ' in live and t + ' ' not in fwtext and e.split()[0] not in ('comment', 'customtext', 'lexeme')]
        dead = lambda n: (snaps.get(IDS[n].lower()) or {}).get('DeletedAt') or (snaps.get(IDS[n].lower()) or {}).get('Merged')
        for n, d, e in steps:
            q = e.split()
            if q[0] not in ('restore', 'restorepart') or q[1] not in IDS or not dead(q[1]): continue
            kinds = {'w': ('delword',), 'g': ('delword', 'delsense'), 'x': ('delword', 'delsense', 'delexample')}[q[1][0]]
            later = [f'{m} {b} {f}' for m, b, f in steps if m > n and (f.split()[0] in kinds and (f.split()[0] != 'del' + {'w': 'word', 'g': 'sense', 'x': 'example'}[q[1][0]] or f.split()[1] == q[1]) or 'merge' in f and 'undo' not in f)]
            if not later: bad.append(f'{q[1]} was restored in step {n} by {d}, nobody deleted it later, and it is gone')
        if fwgone: bad.append({'shown, but not in FieldWorks': fwgone})
    except Error as z: bad.append('FAILED ' + str(z)[:1500])
    log.write(json.dumps(bad, indent=1, ensure_ascii=False)); log.close()
    if not bad:
        for d in os.listdir(W):
            if d != 'log.txt': shutil.rmtree(W + '/' + d) if os.path.isdir(W + '/' + d) else None
    print(seed, f'{len(steps)} edits, {sum(1 for t in texts)} texts', 'equal' if not bad else json.dumps(bad, ensure_ascii=False)[:1800], flush=True)
if __name__ == '__main__':
    for s in range(int(sys.argv[1]), int(sys.argv[1]) + int(sys.argv[2])): history(s)
