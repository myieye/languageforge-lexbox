#!/usr/bin/env python3
"""matrix.py [cell ...]: per new kind of change, old and new versions share one project through a real LexBoxApi"""
from obnlib import *
import hashlib, uuid
B = ROOT + '/base'
IDS = json.load(open(B + '/ids.json')); IDS['vt:own'] = str(uuid.UUID(bytes_le=hashlib.md5(b'vt').digest()))
FEATURES = {
 'variants': ['variant w1 w2', 'variant w13 w1 g1a', 'editvariant w8'],
 'variant deleted': ['variant w0 w9', 'delvariant w0'],
 'variant types': ['varianttype', 'varianttypename vt:0', 'delvarianttype vt:own'],
 'merge': ['merge w2 w1 g2a g1a'],
 'merge, undone': ['merge w2 w1 g2a g1a', 'undomerge w2'],
 'merge, deleted': ['merge w2 w1 g2a g1a', 'delword w1'],
 'links to meanings': ['component w1 w13 g13a', 'component w8 w1 g1a', 'movesense g1a w2'],
 'custom fields': ['customfield', 'editfield cf:Elder'],
 'custom field deleted': ['delfield cf:Usage tips'],
 'custom texts': ['customtext w1 g1a', 'customtext w2 g2b', 'customexample g1a'],
 'reversal entries': ['editreversal rev:rev1 g2a rev:rev2', 'delreversal rev:rev7'],
 'reviewed marks': ['reviewed w1', 'reviewed w2', 'unreviewed w2', 'reviewed w7'],
 'subsenses': ['subsense g2b g2a', 'subsense g1b g1a', 'subsense g9sub'],
 'default view': ['view V', 'defaultview V'],
 'read-only fields in views': ['readonlyview A', 'viewname A'],
 'comment on a meaning': ['comment Sense g1a', 'comment Sense g2b', 'comment ExampleSentence x1a'],
 'a word at once': ['wholeword w1', 'wholeword w2'],
 'word list': ['wordlist'],
 'where items land': ['between w1 g1a g1b n1', 'between w1 g1a new:n1 n2', 'between w1 g1a new:n1 n3', 'delsense g3a', 'between w3 g3a g3b n4', 'between w3 g3b g3a n5', 'movebetween g2a w2 g2b - Reorder', 'movebetween g7b w1 g1a new:n1 Reparent', 'examplebetween g1a first', 'examplebetween g1a mid', 'examplebetween g2a after', 'componentbetween w4 w6', 'componentbetween w4 w3'],
 'pictures': ['picture g1a p1 - -', 'picture g1a p2 - -', 'picture g1a p3 new:p1 new:p2', 'picture g1a p4 new:p1 new:p2', 'picture g1a p5 new:p1 new:p3', 'movepicture g1a p2 - new:p1', 'picture g1a p6 g9a new:p1', 'movepicture g1a p5 new:p2 new:p1'],
 'saves that can be refused': ['checkedsave w1', 'checkedsave w2', 'checkedsave w9', 'checkeddelete w12'],
 'variant loses its main word': ['variant w1 w13', 'variant w8 w13', 'delword w7', 'delword w13'],
 'variant, main word restored': ['delword w7', 'restoreword w7'],
}
GROUPS = {
 'variants and their types': ['variants', 'variant deleted', 'variant types'], 'merge': ['merge'], 'merge, undone': ['merge, undone'], 'merge, deleted': ['merge, deleted'], 'links to meanings': ['links to meanings'],
 'custom fields and texts': ['custom texts', 'custom fields', 'custom field deleted'], 'reversal and reviewed': ['reversal entries', 'reviewed marks'], 'subsenses': ['subsenses'],
 'views and comments': ['default view', 'read-only fields in views', 'comment on a meaning'], 'words at once': ['a word at once', 'word list'],
 'where items land': ['where items land'], 'pictures': ['pictures'], 'saves that can be refused': ['saves that can be refused'], 'variant loses its main word': ['variant loses its main word'], 'variant, main word restored': ['variant, main word restored'] }
FEATURES['all'] = [e for k in ('variants', 'variant types', 'custom fields', 'custom texts', 'reversal entries', 'reviewed marks', 'subsenses', 'default view', 'read-only fields in views', 'comment on a meaning', 'a word at once', 'word list', 'links to meanings', 'merge') for e in FEATURES[k] if e != 'subsense g9sub']
OFFLINE = {
 'rel': ['note w1', 'gloss g1a', 'newsense w2', 'movesense g2b w3', 'component w4 w3 g3a', 'pos g2a pos:ObnVerb', 'delword w10', 'delsense g3b', 'comment Entry w1', 'gloss g7a'],
 'old': ['citation w2', 'definition g1b', 'newexample g2a', 'delcomponent w4 w1', 'domain g1a dom:3', 'litmeaning w8', 'example g9a', 'posname pos:ObnNoun'],
 'mid': ['litmeaning w1', 'definition g2a', 'gloss g1b', 'note w2', 'movesense g7b w8', 'delword w11', 'example g1a', 'component w5 w6', 'lexeme w7', 'view M', 'variant w6 w12', 'between w1 g1a g1b m1', 'customtext w5 g5a', 'subsense g6b g6a', 'examplebetween g1a first'],
 'new2': ['note w3', 'newsense w1', 'gloss g8a', 'customtext w3 g3a'],
}
DELETES = {'rel': ['note w1', 'gloss g2a', 'delword w2', 'delsense g1b', 'delword w8'], 'old': ['definition g2b', 'movesense g1a w3', 'note w2', 'delpos pos:ObnNoun'], 'mid': ['delsense g1a', 'delword w7', 'gloss g2b', 'newexample g1a'], 'new2': ['note w3', 'gloss g8a', 'newsense w1']}
LATER = {
 'rel': ['definition g1a', 'newexample g1b', 'reorder w1', 'gloss g2a', 'delsense g2b', 'newword rel', 'component w1 w9 g9a'],
 'old': ['litmeaning w2', 'newsense w1', 'pos g1a pos:Adverb', 'reply new1 Entry w1'],
 'mid': ['citation w1', 'newexample g2a', 'movesense g1b w3', 'gloss g3a', 'delword w12', 'merge w5 w6', 'between w1 g1a g1b m2', 'wholeword w6'],
 'new2': ['litmeaning w3', 'definition g8a', 'reviewed w3'],
}
V = {n: Version(n) for n in ('rel', 'mid', 'new')}
VERSION = {'rel': 'rel', 'old': 'old', 'mid': 'mid', 'new1': 'new', 'new2': 'new', 'fresh': 'new'}
def plain(c):
    # an unread change keeps the camelCase names that it had on the wire (#244 reads them)
    low = lambda x: {k[:1].lower() + k[1:]: low(v) for k, v in x.items()} if isinstance(x, dict) else [low(v) for v in x] if isinstance(x, list) else x
    return low(json.loads(c))
def shows(a, b):
    """what a user of the older version sees otherwise, apart from what it has no place for"""
    r = []
    x, y = ({e['Id']: e for e in z['entries']} for z in (a, b))
    r += ['word only here: ' + words(x[i]['LexemeForm']) for i in x.keys() - y.keys()] + ['word missing here: ' + words(y[i]['LexemeForm']) for i in y.keys() - x.keys()]
    def walk(p, q, at):
        if isinstance(p, dict) and isinstance(q, dict):
            for k in p.keys() & q.keys(): yield from walk(p[k], q[k], at + '.' + k)
        elif isinstance(p, list) and isinstance(q, list) and len(p) == len(q):
            for i, (m, n) in enumerate(zip(p, q)): yield from walk(m, n, f'{at}[{i}]')
        elif isinstance(p, str) and isinstance(q, str) and micro(p) == micro(q): return
        elif p != q: yield f'{at}: {words(p)[:150]} <> {words(q)[:150]}'
    for i in x.keys() & y.keys(): r += list(walk(x[i], y[i], x[i]['LexemeForm'].get('seh', '')))[:4]
    if len(a['threads']) != len(b['threads']): r.append(f"comment threads {len(a['threads'])} <> {len(b['threads'])}")
    r += list(walk(sorted(a['views'], key=lambda v: v['Id']), sorted(b['views'], key=lambda v: v['Id']), 'views'))
    return r[:12]
def words(x): return json.dumps(x, ensure_ascii=False)
SERVER = next((a[9:] for a in sys.argv if a.startswith('--server=')), 'new')
def cell(name, edits, offline, work, server=SERVER):
    out = dict(name=name, edits=edits, problems=[], failedEdits=[], sees={}); bad = out['problems'].append
    shutil.rmtree(work, ignore_errors=True); os.makedirs(work); D = lambda d: f'{work}/{d}'
    server_load(server, B + '/server-new.copy')
    quick = '--quick' in sys.argv; olds = ('rel', 'mid')
    devs = ['new1', *olds, 'new2']
    for d in devs: copy(B + '/' + VERSION[d], D(d))
    typed = {}
    def edit(d, e, tag):
        try: V[VERSION[d]]('edit', dev=D(d), name=e, tag=tag, ids=IDS); typed[tag] = typed.get(tag, []) + [e]
        except Error as x: out['failedEdits'].append(f'{d} {e}: {str(x).splitlines()[0][:200]}')
    def exchange(label):
        for turn in range(6):
            moved = 0
            for d in devs:
                v = V[VERSION[d]]
                try: r = v('sync', dev=D(d), server=server, wire=D(d) + '.wire'); moved += r['down'] + r['up']
                except Error as x: bad(f'{label}: {d} can\'t sync: {str(x)[:700]}')
                odd = [l for l in v.logs if 'parameterless' not in l and 'Sensitive data' not in l and 'collator' not in l and 'locale' not in l]
                if odd: out.setdefault('logs', {}).setdefault(d, []).extend(l[:260] for l in odd if l[:260] not in out['logs'].get(d, []))
            if not moved: return
        bad(f'{label}: never quiet')
    for e in edits: edit('new1', e, 'new1')
    for d, es in ((d, es) for d, es in offline.items() if d in devs):
        for n, e in enumerate(es): edit(d, e, f'{d}-1-{n}')
    exchange('first exchange')
    for d in olds:
        try:
            seen = V[d]('read', dev=D(d)); json.dump(seen, open(D(d) + '.read', 'w'), ensure_ascii=False, indent=1)
            out['sees'][d] = [h for h in V[d]('history', dev=D(d))]; out.setdefault('skipped', {})[d] = V[d]('skipped', dev=D(d))
        except Error as x: bad(f'{d} can\'t show the project: {str(x)[:600]}')
    json.dump(V['new']('read', dev=D('new1')), open(D('new1') + '.read', 'w'), ensure_ascii=False, indent=1)
    old_view = {}
    for d in olds:
        a, b = (json.load(open(D(x) + '.read')) for x in (d, 'new1'))
        out.setdefault('older app shows', {})[d] = shows(a, b)
    for d, es in ((d, es) for d, es in LATER.items() if d in devs):
        for n, e in enumerate(es): edit(d, e, f'{d}-2-{n}')
    exchange('second exchange')
    # everything closed, so that the files can be copied
    for d in devs: V[VERSION[d]]('close', dev=D(d))
    def same(a, b, label):
        r = differ(D(a), D(b))
        if r: bad({label: r})
    same('new1', 'new2', 'two new devices differ'); same('new1', 'mid', 'batch 27 as it is differs from new')
    V['new']('download', dev=D('fresh'), project=PROJECT, server=server); V['new']('close', dev=D('fresh')); same('new1', 'fresh', 'a new download differs')
    def opened(frm, to, ver):
        copy(D(frm), D(to))
        try: V[ver]('open', dev=D(to))
        except Error as x: bad(f'{ver} can\'t open what {frm} wrote: {str(x)[:500]}')
        V[ver]('close', dev=D(to))
    for d in olds: opened(d, d + '-to-new', 'new'); same('new1', d + '-to-new', f'{d} updated to new differs')
    opened('rel', 'rel-to-mid', 'mid'); same('mid', 'rel-to-mid', 'rel updated to mid differs from mid'); opened('rel-to-mid', 'rel-mid-new', 'new'); same('new1', 'rel-mid-new', 'rel to mid to new differs')
    for d, ver in (('rel-to-new', 'new'),) if quick else (('new1', 'new'), ('rel-to-new', 'new'), ('rel', 'rel'), ('mid', 'mid'), ('mid-to-new', 'new')):
        copy(D(d), D(d + '-regen')); V[ver]('regen', dev=D(d + '-regen')); V[ver]('close', dev=D(d + '-regen')); same(d, d + '-regen', f'{d} differs from its own full replay')
    # the changes as they were written, everywhere
    author = {**changes(D('new1'))}
    for d in ('new2', 'fresh', *olds, 'rel-to-new'):
        other = changes(D(d)); miss = author.keys() ^ other.keys(); diff = [k for k in author.keys() & other.keys() if plain(author[k]) != plain(other[k])]
        if miss: bad(f'{d}: {len(miss)} changes only on one side')
        if diff: out.setdefault('stored differently', {})[d] = [len(diff), sorted({json.loads(author[k])['$type'] for k in diff}), author[diff[0]][:500], other[diff[0]][:500]]
    # is anything that was typed lost?
    alive = words([e for t, e in snapshots(D('new1')).values() if not e.get('Obj', e).get('DeletedAt')]); every = words([e for t, e in snapshots(D('new1')).values()])
    out['notShown'] = [f'{t}: {es[0]}{" (only on something deleted)" if t + " " in every else ""}' for t, es in typed.items() if es[0].split()[0] in TEXT and t + ' ' not in alive]
    # FieldWorks: the new server, and one that is updated only now
    try:
        for frm, vers in (('fwh-new', ['new', 'new']),):
            f = D('sync-' + frm); copy(B + '/' + frm, f); res = []
            for ver in vers:
                res.append((ver, V[ver]('headless', dev=f, project=PROJECT, server=server))); V[ver]('close', dev=f)
            out.setdefault('fieldworks', {})[frm] = [f'{a}: {"refused, " + r["refused"] if "refused" in r else str(r["crdt"]) + "/" + str(r["fwdata"])}' for a, r in res]
            last = res[-1][1]
            if last.get('crdt') or last.get('fwdata') or 'refused' in last: bad(f'{frm}: the second sync still changes something: {last}')
            fw = differ(D('new1'), f) if frm == 'fwh-new' and not res[0][1]['crdt'] else []
            if fw: bad({'FwHeadless differs': fw})
    except Error as x: bad('FwHeadless: ' + str(x)[:1200])
    json.dump(out, open(work + '.json', 'w'), indent=1, ensure_ascii=False)
    print('==', name, 'OK' if not out['problems'] else 'PROBLEMS', json.dumps({k: v for k, v in out.items() if k not in ('name', 'sees', 'edits')}, indent=1, ensure_ascii=False)[:9000], flush=True)
TEXT = {'note', 'gloss', 'definition', 'litmeaning', 'citation', 'example', 'newexample', 'newsense', 'newword', 'lexeme', 'comment', 'reply', 'customtext'}
if __name__ == '__main__' and '--devices' in sys.argv or __name__ == '__main__':
    for ver in ('rel', 'mid', 'new'):
        if not os.path.exists(f'{B}/{ver}/shared.sqlite') or '--devices' in sys.argv:
            shutil.rmtree(f'{B}/{ver}', ignore_errors=True); server_load('new', B + '/server-new.copy')
            V[ver]('download', dev=f'{B}/{ver}', project=PROJECT, server='new'); V[ver]('close', dev=f'{B}/{ver}')
    if '--devices' in sys.argv: sys.exit()
    chosen = [a for a in sys.argv[1:] if not a.startswith('-')] or list(FEATURES)
    if '--groups' in sys.argv: FEATURES = {n: [e for g in gs for e in FEATURES[g]] for n, gs in GROUPS.items()}; chosen = [c for c in chosen if c in FEATURES] or list(FEATURES)
    for name in chosen:
        kinds = [('', OFFLINE)] if '--edits' in sys.argv else [(' + deletes', DELETES)] if '--deletes' in sys.argv else [('', OFFLINE), (' + deletes', DELETES)]
        for suffix, offline in kinds:
            t = time.time()
            try: cell(name + suffix, FEATURES[name], offline, f'{ROOT}/{(name + suffix).replace(" ", "-").replace(",", "")}')
            except Error as x: print('== CRASHED', name + suffix, str(x)[:1500], flush=True)
            print(f'   {time.time() - t:.0f}s', {k: (n, round(x)) for k, (n, x) in sorted(TIMES.items(), key=lambda i: -i[1][1])}, flush=True); TIMES.clear()
