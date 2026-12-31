#!/usr/bin/env python3
"""more scenarios: links, comments, picture files, order, what the old one sees at once"""
import scen
from scen import *
S.clear()
def entry(w, d, n):
    for e in w.shown(d):
        if e['Id'].lower() == IDS[n].lower(): return e
def gl(e): return [s['Gloss'].get('en') for s in e['Senses']]
@sc(*A)
def links(w):
    "links to a deleted and restored meaning and word; old apps add and remove some meanwhile"
    w.e('rel', 'component w5 w1 g1a', 'L'); w.e('mid', 'component w6 w1'); w.sync(); w.fw(); w.sync()
    w.e('new1', 'delword w1'); w.sync('new1'); w.fw(); w.sync('new1'); a = w.e('rel', 'component w3 w1 g1b'); w.e('mid', 'delcomponent w4 w1'); w.e('new1', 'restore w1'); w.sync('new1'); w.fw(); w.sync('rel', 'mid', 'new1', 'new1'); w.fw(); w.end(['g1a'])
    for d in ('rel', 'mid', 'new1'):
        forms = sorted(c['ComplexFormHeadword'] for c in entry(w, d, 'w1')['ComplexForms'])
        if forms != ['w3', 'w5', 'w6']: w.bad.append(f'{d}: complex forms of w1 are {forms}, expected w3 w5 w6 (w4 was removed)')
@sc(*A)
def order(w):
    "the restored one is back at its place, also in old apps and FieldWorks"
    w.e('new1', 'newsense w1', 'S3'); w.sync(); w.fw(); w.sync(); w.e('new1', 'delsense g1b'); w.sync('new1', 'rel'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart g1b'); w.end(['g1b'])
    for d in ('rel', 'mid', 'new1'):
        if gl(entry(w, d, 'w1')) != ['g1a', 'g1b', 'S3 new meaning']: w.bad.append(f'{d} order {gl(entry(w, d, "w1"))}')
    f = [e for e in w.shown('fw') if e['Guid'].lower() == IDS['w1'].lower()][0]; o = [s['gloss'] for s in f['senses']]
    if o != ['g1a', 'g1b', 'S3 new meaning']: w.bad.append(f'FieldWorks order {o}')
@sc(*A)
def subsense_order(w):
    "FieldWorks puts a subsense first, an old app reorders the flat list; the tree of FieldWorks stays"
    w.e('fw', 'subsense g1b g1a'); w.e('fw', 'newsub g1a', 'n1'); w.fw(); w.sync(); w.e('fw', 'firstsense g1b'); w.fw(); w.sync('new1'); w.e('rel', 'reorder w1'); w.sync('rel'); w.fw(); w.end(['g1b', 'n1 fw sub'])
    f = [e for e in w.shown('fw') if e['Guid'].lower() == IDS['w1'].lower()][0]
    w.log.append('FieldWorks: ' + json.dumps([(s['gloss'], [x['gloss'] for x in s['senses']]) for s in f['senses']]) + ' rel ' + str(gl(entry(w, 'rel', 'w1'))) + ' new ' + str(gl(entry(w, 'new1', 'w1'))))
@sc(*A)
def comments(w):
    w.e('rel', 'comment Entry w1', 'c1'); w.e('mid', 'comment Sense g1a', 'c2'); w.sync(); w.e('new1', 'delword w1'); w.sync('new1'); w.e('rel', 'reply c1 Entry w1', 'r1'); w.e('mid', 'comment Sense g1b', 'c3'); w.e('new1', 'restore w1'); w.sync('new1', 'rel', 'mid', 'new1'); w.end([])
    for d in ('rel', 'mid', 'new1', 'new2'):
        t = json.dumps(V[w.ver[d]]('read', dev=w.D(d))['threads']); V[w.ver[d]]('close', dev=w.D(d))
        for x in ('c1 comment', 'c2 comment', 'c3 comment', 'r1 reply'):
            if x not in t: w.bad.append(f'{d} lacks {x}')
@sc(*A)
def restored_twice_deleted_by_update(w):
    "the updated device has an unsent delete of what was restored meanwhile: its later delete wins, and can be taken back there"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.sync('new1'); w.e('rel', 'delsense g1a'); w.up('rel', 'new'); w.sync('rel'); w.fw(); w.sync('new1', 'mid')
    for d in ('new1', 'mid', 'fw'):
        if 'x1a' in json.dumps(w.shown(d)): w.bad.append(d + ' still shows it')
    w.e('rel', 'restorepart g1a'); w.end(['x1a', 'g1a', 'caption 1'])
@sc(*A)
def old_moves_example_parent(w):
    "an old app moves a meaning to another word while the new one deletes and restores the word it came from"
    t = w.e('rel', 'movesense g1a w5'); u = w.e('rel', 'newexample g1a'); w.e('new1', 'delword w1'); w.sync('new1'); w.fw(); w.sync('new1'); w.e('new1', 'restore w1'); w.sync('new1'); w.fw(); w.sync('rel', 'new1'); w.end([u + ' new example', 'x1a', 'g1b', 'caption 1'])
@sc(*A)
def fw_edits_deleted(w):
    "FieldWorks edits a meaning that the new app deleted and restores later"
    w.e('new1', 'delsense g1a'); w.sync('new1'); w.e('fw', 'gloss g1a', 'F'); w.fw(); w.sync('new1'); w.e('new1', 'restorepart g1a'); w.sync('new1'); w.fw(); w.end(['x1a', 'caption 1'])
    w.log.append('gloss is ' + str(gl(entry(w, 'new1', 'w1'))))
if __name__ == '__main__':
    for n in sys.argv[1:] or list(S):
        devs, fn = S[n]; t = time.time(); w = None
        try: w = W(n, devs); fn(w); bad, log = w.bad, w.log
        except Error as x: bad, log = ['FAILED ' + str(x)[:1800]], w.log if w else []
        except Exception: bad, log = ['HARNESS ' + traceback.format_exc()[-1500:]], w.log if w else []
        for v in V.values():
            pass
        print('==', n, 'ok' if not bad else 'PROBLEMS ' + json.dumps(bad, indent=1, ensure_ascii=False)[:5000], '|', '; '.join(log)[:1500], f'{time.time() - t:.0f}s', flush=True)
