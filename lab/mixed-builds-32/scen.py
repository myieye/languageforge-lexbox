#!/usr/bin/env python3
"""scen.py [names]: what each person expects, step by step. Devices rel, mid (old apps), new1, new2, fw (FieldWorks). Env SRV=new|new+ (setting of #389)"""
from obnlib import *
import sys, hashlib, uuid, traceback
B = ROOT + '/base'; IDS = json.load(open(B + '/ids.json'))
HL = os.environ.get('SRV', 'new'); SERVER = 'new2' if '+' in HL else os.environ.get('SV', 'new')
made = lambda n: str(uuid.UUID(bytes_le=hashlib.md5(n.encode()).digest()))
V = {n: Version(n) for n in ('rel', 'mid', 'new', HL)}
VERS = {'rel': 'rel', 'rel2': 'rel', 'mid': 'mid', 'mid2': 'mid', 'new1': 'new', 'new2': 'new'}
class W:
    def __init__(s, name, devs):
        s.name = name; s.ver = {d: VERS[d] for d in devs}; s.dir = f'{ROOT}/scen{HL}/{name}'; shutil.rmtree(s.dir, ignore_errors=True); os.makedirs(s.dir); s.bad = []; s.n = 0; s.log = []
        server_load(SERVER, B + '/server-new.copy'); copy(B + '/fwh-new', s.D('fwh'))
        for d in devs: copy(f'{B}/dev/{d}', s.D(d))
    def D(s, d): return f'{s.dir}/{d}'
    def e(s, d, what, tag=None, refused=False):
        s.n += 1; tag = tag or f'{d}-{s.n}'
        try:
            if d == 'fw': V[HL]('close', dev=s.D('fwh')); V[HL]('fwedit', dev=s.D('fwh'), what=what, ids=IDS, tag=tag)
            else: V[s.ver[d]]('edit', dev=s.D(d), name=what, tag=tag, ids=IDS)
            if refused: s.bad.append(f'{d} {what}: should have been refused')
        except Error as x:
            if not refused: s.bad.append(f'{d} {what} refused: {str(x).splitlines()[0][:300]}')
        return tag
    def sync(s, *devs):
        for d in devs or s.ver:
            v = V[s.ver[d]]; r = v('sync', dev=s.D(d), server=SERVER); odd = [l for l in v.logs if not any(k in l for k in ('parameterless', 'Sensitive', 'ollator', 'locale'))]
            if odd: s.log.append(f'{d}: {odd[0][:300]}')
    def fw(s):
        r = V[HL]('headless', dev=s.D('fwh'), project=PROJECT, server=SERVER); V[HL]('close', dev=s.D('fwh')); s.log.append(f'fw {r["crdt"]}/{r["fwdata"]}'); return r
    def up(s, d, to): V[s.ver[d]]('close', dev=s.D(d)); s.ver[d] = to; V[to]('open', dev=s.D(d))
    def shown(s, d):
        if d == 'fw': return V[HL]('fwread', dev=s.D('fwh'))
        return V[s.ver[d]]('read', dev=s.D(d))['entries']
    def end(s, shown=(), gone=(), quiet=True):
        s.sync(); r1 = s.fw(); s.sync(); r = s.fw(); s.sync(); s.sync()
        if r['crdt'] or r['fwdata']: s.bad.append(f'second FieldWorks sync not quiet: {r["crdt"]}/{r["fwdata"]} after {r1["crdt"]}/{r1["fwdata"]}')
        devs = list(s.ver)
        for d in [*devs, 'fw']:
            t = json.dumps(s.shown(d), ensure_ascii=False).lower()
            for x in shown:
                if x.lower() not in t: s.bad.append(f'{d} ({s.ver.get(d, "FieldWorks")}) lacks "{x}"')
            for x in gone:
                if x.lower() in t: s.bad.append(f'{d} ({s.ver.get(d, "FieldWorks")}) still has "{x}"')
        for d in devs: V[s.ver[d]]('close', dev=s.D(d))
        V['new']('download', dev=s.D('fresh'), project=PROJECT, server=SERVER); V['new']('close', dev=s.D('fresh'))
        for d in devs:
            if s.ver[d] != 'new': copy(s.D(d), s.D(d + '-up')); V['new']('open', dev=s.D(d + '-up')); V['new']('close', dev=s.D(d + '-up'))
        for d in devs + ['fwh']:
            p = s.D(d if s.ver.get(d, 'new') == 'new' else d + '-up'); x = differ(s.D('fresh'), p)
            if x: s.bad.append({f'new download <> {d}': x})
        copy(s.D('fresh'), s.D('regen')); V['new']('regen', dev=s.D('regen')); V['new']('close', dev=s.D('regen')); x = differ(s.D('fresh'), s.D('regen'))
        if x: s.bad.append({'<> its replay': x})
S = {}
def sc(*devs):
    def f(fn): S[fn.__name__] = (devs, fn); return fn
    return f
A = ('rel', 'mid', 'new1', 'new2')
def subs(w): return w.n
@sc(*A)
def meaning_late_edits(w):
    "deleted and restored in the new app, edited meanwhile by old and middle ones that knew of neither"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('new1', 'restorepart g1a')
    t = [w.e('rel', 'gloss g1a'), w.e('rel', 'newexample g1a'), w.e('mid', 'definition g1a'), w.e('mid', 'newpicture g1a'), w.e('mid', 'comment Sense g1a')]
    w.sync('new1', 'rel', 'mid'); w.end([t[0] + ' gloss', t[1] + ' new example', t[2] + ' definition', t[3] + ' caption', 'x1a', 'caption 1'])
@sc(*A)
def meaning_fw_between(w):
    "the same, with a FieldWorks sync after each step"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.sync('new1'); w.fw()
    t = [w.e('rel', 'gloss g1a'), w.e('rel', 'newexample g1a'), w.e('mid', 'definition g1a'), w.e('mid', 'newpicture g1a')]
    w.sync('rel'); w.fw(); w.sync('mid'); w.fw(); w.end([t[0] + ' gloss', t[1] + ' new example', t[2] + ' definition', t[3] + ' caption', 'x1a', 'caption 1'])
@sc(*A)
def example_late_edits(w):
    w.e('new1', 'delexample x1a'); w.sync('new1'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart x1a'); t = [w.e('rel', 'example g1a'), w.e('mid', 'translation x1a')]
    w.sync('rel', 'mid'); w.sync('new1'); w.fw(); w.end([t[0] + ' example', t[1] + ' reference edit', 'translation 10'])
def redelete(old):
    def f(w):
        "an old app sees the restored one and deletes it again; then the new one restores it once more"
        w.e('new1', 'delsense g1a'); w.e('new1', 'delexample x2a'); w.sync('new1', 'rel', 'mid'); w.e('new1', 'restorepart g1a'); w.e('new1', 'restorepart x2a'); w.sync('new1', 'rel', 'mid'); w.fw()
        g = w.e(old, 'gloss g1a'); w.sync(old); w.e(old, 'delsense g1a'); w.e(old, 'delexample x2a'); w.sync(old); w.fw(); w.sync()
        for d in ('rel', 'mid', 'new1', 'fw'):
            s = json.dumps(w.shown(d))
            if g in s or 'x2a' in s: w.bad.append(f'{d} still shows what {old} deleted again')
        w.e('new2', 'restorepart g1a'); w.e('new2', 'restorepart x2a'); w.sync('new2'); w.end([g + ' gloss', 'x1a', 'x2a', 'caption 1'])
    return f
S['redelete_rel'] = (A, redelete('rel')); S['redelete_mid'] = (A, redelete('mid'))
@sc(*A)
def redelete_stays(w):
    w.e('new1', 'delsense g1a'); w.e('new1', 'delexample x2a'); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('new1', 'restorepart x2a'); w.sync('new1'); w.sync('rel', 'mid'); w.fw()
    w.e('rel', 'delsense g1a'); w.e('mid', 'delexample x2a'); w.end([], ['g1a', 'x1a', 'x2a'])
@sc(*A)
def parent_deleted_by_old(w):
    "the word of a restored meaning is deleted by an old app that knows nothing of it"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('rel', 'delword w1'); w.sync('new1'); w.fw(); w.sync('rel'); w.end([], ['g1a', 'g1b'])
@sc(*A)
def word_late_parts(w):
    "a word is deleted and restored; old apps add parts to it meanwhile, which arrive later"
    w.e('new1', 'delword w1'); w.sync('new1'); w.fw(); w.sync('new1'); w.e('new1', 'restore w1'); w.sync('new1')
    t = [w.e('rel', 'newsense w1'), w.e('rel', 'newexample g1a'), w.e('mid', 'newexample g1b'), w.e('mid', 'newpicture g1b'), w.e('rel', 'note w1'), w.e('mid', 'movesense g3b w1')]
    w.fw(); w.sync('rel'); w.fw(); w.sync('mid'); w.sync('new1'); w.sync('new1'); w.end([t[0] + ' new meaning', t[1] + ' new example', t[2] + ' new example', t[3] + ' caption', t[4] + ' note', 'g1a', 'x1b', 'g3b', 'x3b', 'caption 1'])
@sc(*A)
def word_deleted_by_old_restored(w):
    w.e('rel', 'delword w1'); w.e('mid', 'newsense w1', 'midA'); w.e('new2', 'definition g1a', 'newA'); w.sync('rel'); w.sync('new1'); w.e('new1', 'restore w1'); w.sync('new1', 'mid', 'new2', 'new1', 'rel')
    t = w.e('rel', 'note w1'); w.end([t + ' note', 'midA new meaning', 'newA definition', 'g1b', 'x1a', 'caption 1', 'g4a'])
@sc(*A)
def subsenses_fw(w):
    "subsenses are moved in FieldWorks while old apps reorder, move and delete"
    w.e('fw', 'subsense g1b g1a'); w.e('fw', 'movesense g9sub w2'); w.e('fw', 'newsub g2a', 'fwN'); t = [w.e('rel', 'reorder w1'), w.e('rel', 'gloss g1b'), w.e('mid', 'gloss g9sub'), w.e('mid', 'movesense g2b w3')]
    w.fw(); w.sync(); w.fw(); w.e('fw', 'topsense g1b'); w.e('fw', 'firstsubsense g2a g3a'); w.fw(); w.sync(); w.end([t[1] + ' gloss', t[2] + ' gloss', 'fwN fw sub', 'g2b', 'g2a'])
@sc(*A)
def subsense_restore(w):
    "a meaning with subsenses is deleted by an old app; the new one restores it and them; FieldWorks moves them"
    w.e('fw', 'subsense g1b g1a'); w.fw(); w.sync(); w.e('rel', 'delsense g1a'); w.sync('rel', 'new1'); w.fw(); w.sync('new1', 'mid')
    b = json.dumps(w.shown('new1')); w.log.append('subsense ' + ('kept' if 'g1b' in b else 'gone') + ' when its meaning was deleted')
    w.e('new1', 'restorepart g1a')
    if 'g1b' not in b: w.e('new1', 'restorepart g1b')
    w.sync('new1'); w.fw(); w.sync('rel', 'mid'); t = w.e('rel', 'gloss g1b'); w.e('fw', 'subsense g1b g2a'); w.sync('rel'); w.fw(); w.end([t + ' gloss', 'g1a', 'x1b', 'x1a'])
@sc(*A)
def subsense_moved_then_restored(w):
    "the subsense is deleted in the new app, its parent goes to another word in FieldWorks, then it is restored"
    w.e('fw', 'subsense g1b g1a'); w.fw(); w.sync(); w.e('new1', 'delsense g1b'); w.sync('new1'); w.fw(); w.e('fw', 'movesense g1a w2'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart g1b'); t = w.e('mid', 'gloss g1b'); w.sync(); w.fw(); w.end([t + ' gloss', 'g1a', 'x1b'])
@sc(*A)
def subsense_parent_deleted_in_fw(w):
    w.e('fw', 'subsense g1b g1a'); w.fw(); w.sync(); t = w.e('rel', 'gloss g1b'); w.e('fw', 'delsense g1a'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('new1', 'restorepart g1b'); w.sync('new1', 'rel'); w.fw(); w.end([t + ' gloss', 'g1a', 'x1a', 'x1b', 'caption 1'])
@sc(*A)
def reviewed(w):
    w.e('new1', 'reviewed w1'); w.e('new1', 'reviewed w2'); w.sync('new1'); w.fw(); t = [w.e('rel', 'note w1'), w.e('mid', 'gloss g2a')]; w.sync(); w.e('new2', 'unreviewed w1'); w.e('new1', 'delword w2'); w.sync('new1', 'new2'); w.e('new1', 'restore w2'); w.sync(); w.e('rel', 'delword w1'); w.sync('rel', 'new1'); w.e('new1', 'restore w1'); w.sync(); w.end([t[0] + ' note', t[1] + ' gloss'])
@sc(*A)
def pictures(w):
    t = [w.e('rel', 'newpicture g1a'), w.e('mid', 'newpicture g1b'), w.e('new1', 'newpicture g2a'), w.e('fw', 'newpicture g3a')]; w.sync(); w.fw(); w.sync()
    t += [w.e('rel', 'caption pic:g2a'), w.e('mid', f'caption @{t[2]}newpicture_g2a'), w.e('rel', 'delpicture pic:g3a')]; w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('new1', 'delword w2'); w.sync('new1'); w.fw(); w.sync('new1'); w.e('new1', 'restore w2'); w.sync('new1')
    w.sync('rel', 'mid'); w.fw(); w.end([t[0] + ' caption', t[1] + ' caption', t[3] + ' fw caption', t[4] + ' caption edit', t[5] + ' caption edit', 'caption 1'], ['caption 3'])
def update(path):
    def f(w):
        "an old device is updated while it has unsent edits of what the new app deleted and restored"
        w.e('new1', 'delsense g1a'); w.e('new1', 'delexample x2a'); w.e('new1', 'delword w3'); w.sync('new1'); w.fw(); w.sync('new1'); 
        t = [w.e('rel', 'gloss g1a'), w.e('rel', 'example g2a'), w.e('rel', 'newsense w3'), w.e('rel', 'newpicture g3b'), w.e('rel', 'newword n1')]
        w.e('new1', 'restorepart g1a'); w.e('new1', 'restorepart x2a'); w.e('new1', 'restore w3'); w.sync('new1'); w.fw()
        for v in path: w.up('rel', v); t.append(w.e('rel', 'definition g1a')); t.append(w.e('rel', 'note w3'))
        w.sync('rel'); w.fw(); w.sync(); u = w.e('rel', 'citation w3'); w.end([t[0] + ' gloss', t[1] + ' example', t[2] + ' new meaning', t[3] + ' caption', t[4] + ' n1', t[-2] + ' definition', t[-1] + ' note', u + ' citation', 'g3a', 'x3a'])
    return f
S['update_to_mid'] = (A, update(['mid'])); S['update_to_new'] = (A, update(['new'])); S['update_mid_then_new'] = (A, update(['mid', 'new']))
@sc(*A)
def updated_then_restores(w):
    "the old device deleted, was updated without a sync, and restores what it deleted itself"
    w.e('rel', 'delsense g1a'); w.e('rel', 'delword w2'); t = [w.e('mid', 'gloss g1a'), w.e('mid', 'newsense w2')]; w.up('rel', 'new'); w.e('rel', 'restorepart g1a'); w.e('rel', 'restore w2'); w.sync('rel', 'mid', 'rel'); w.fw(); w.end([t[0] + ' gloss', t[1] + ' new meaning', 'x1a', 'g2a', 'x2b', 'caption 2'])
@sc(*A)
def fw_deletes(w):
    "deleted in FieldWorks, restored in the new app while old ones edit"
    w.e('fw', 'delsense g1a'); w.e('fw', 'delword w2'); w.e('fw', 'delexample x3a'); w.fw(); t = [w.e('rel', 'gloss g1a'), w.e('mid', 'newsense w2'), w.e('rel', 'example g3a')]; w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('new1', 'restore w2'); w.e('new1', 'restorepart x3a'); w.sync('new1'); w.fw(); w.sync('rel', 'mid', 'new1'); w.fw(); w.end([t[0] + ' gloss', t[1] + ' new meaning', t[2] + ' example', 'g2a', 'x2a', 'x1a', 'caption 1', 'caption 2'])
@sc(*A)
def fw_merge(w):
    "merged in FieldWorks while old apps edit the merged word"
    w.e('fw', 'merge w2 w1'); w.fw(); t = [w.e('rel', 'gloss g2a'), w.e('mid', 'newexample g2b'), w.e('new2', 'definition g2a')]; w.sync(); w.fw(); u = [w.e('rel', 'definition g2b'), w.e('mid', 'gloss g1b')]; w.sync(); w.end([t[0] + ' gloss', t[1] + ' new example', t[2] + ' definition', u[0] + ' definition', u[1] + ' gloss', 'caption 2'])
@sc(*A)
def fw_merge_restored(w):
    "merged in FieldWorks, and the new app restores the merged word; then an old one edits both"
    w.e('fw', 'merge w2 w1'); w.fw(); w.sync(); w.e('new1', 'restore w2'); w.sync('new1', 'rel', 'mid'); w.fw(); w.sync(); t = [w.e('rel', 'note w2'), w.e('mid', 'gloss g2a'), w.e('rel', 'citation w1')]; w.end([t[0] + ' note', t[1] + ' gloss', t[2] + ' citation', 'g2b', 'g1a'])
@sc(*A)
def restore_vs_fw_move(w):
    "restored in the new app while FieldWorks moves the same meaning, and while an old app moves its example's meaning"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.e('fw', 'movesense g1a w5'); w.sync('new1'); w.fw(); t = w.e('rel', 'movesense g1a w6'); u = w.e('rel', 'gloss g1a'); w.sync('rel'); w.fw(); w.end([u + ' gloss', 'x1a', 'caption 1'])
@sc(*A)
def two_restore(w):
    "both new devices restore the same, an old one deletes the word in between"
    w.e('new1', 'delsense g1a'); w.e('new1', 'delword w2'); w.sync('new1', 'new2'); w.e('new1', 'restorepart g1a'); w.e('new2', 'restorepart g1a'); w.e('new1', 'restore w2'); w.e('new2', 'restore w2'); t = w.e('mid', 'newexample g2a'); w.sync(); w.fw(); w.end([t + ' new example', 'g1a', 'x1a', 'g2b'])
if __name__ == '__main__':
    for n in [a for a in sys.argv[1:]] or list(S):
        devs, fn = S[n]; t = time.time(); w = None
        try: w = W(n, devs); fn(w); bad, log = w.bad, w.log
        except Error as x: bad, log = ['FAILED ' + str(x)[:1800]], w.log if w else []
        except Exception: bad, log = ['HARNESS ' + traceback.format_exc()[-1500:]], []
        print('==', n, 'ok' if not bad else 'PROBLEMS ' + json.dumps(bad, indent=1, ensure_ascii=False)[:5000], '|', '; '.join(log)[:1500], f'{time.time() - t:.0f}s', flush=True)
