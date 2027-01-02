#!/usr/bin/env python3
"""olderapps.py [on|1|2|B ...]: somebody merges w2 into w1 (g2a into g1a) in FieldWorks. What each app then shows, and what is left of what was typed.
on: only the merge, as #256. 1: the merge, then the moves and the delete for older apps. 2: the same, and new apps skip those. B: only moves and delete.
1, 2 and B need prototype-of-a.patch. on, off: the setting. released: FwHeadless of the December 1 release, as today."""
import sys
from obnlib import *
import obnlib
B = ROOT + '/base'; IDS = json.load(open(B + '/ids.json'))
VER = {'rel': 'rel', 'mid': 'mid', 'new1': 'new', 'new2': 'new'}
FINAL = ('new2', 'rel', 'mid')
# name: (edits that reach the server before the merge, edits made offline before it, edits after the app has seen it, by whom)
CASES = {
 'nothing': ([], [], []),
 'online: types into w2': (['note w2', 'gloss g2a'], [], []),
 'online: types every text of w2': (['note w2', 'citation w2', 'litmeaning w2', 'gloss g2a', 'definition g2a', 'newexample g2a'], [], []),
 'online: types the note of both': (['note w1', 'note w2'], [], []),
 'offline: types into w2': ([], ['note w2', 'gloss g2a'], []),
 'online: moves and adds a meaning': (['movesense g2b w3', 'newsense w2'], [], []),
 'offline: moves and adds a meaning': ([], ['movesense g2b w3', 'newsense w2'], []),
 'offline: deletes w1': ([], ['delword w1'], []),
 'offline: deletes w2': ([], ['delword w2'], []),
 'later: types into w2': ([], [], ['note w2', 'gloss g2b', 'newsense w2']),
 'later: deletes w1': ([], [], ['delword w1']),
 'later: deletes the combined meaning': ([], [], ['delsense g1a']),
 'later: deletes a link that came along': ([], [], ['unlink w4 g2']),
}
def text(dev):
    """entries as this version shows them"""
    r = V[VER[dev]]('read', dev=D(dev)); f = lambda e: e['LexemeForm'].get('seh', '?'); out = []
    for e in sorted(r['entries'], key=f):
        if e['Id'] in (IDS['w1'], IDS['w2'], IDS['w3'], IDS['w4']) or 'new' in f(e):
            typed = [k for k in ('Note', 'CitationForm', 'LiteralMeaning') if any(t in json.dumps(e[k]) for t in ('typed',))]
            out.append(f"{f(e)}({' '.join(short(s) for s in e['Senses'])}){'+' + ','.join(typed) if typed else ''}" + (f">{','.join(sorted(c['ComponentHeadword'] or '?' for c in e['Components']))}" if e['Components'] else ''))
    return ' '.join(out)
def short(s):
    g = s['Gloss'].get('en', '?'); names = {v: k for k, v in IDS.items()}
    return names.get(s['Id'], 'NEW') + ('*' if 'typed' in g else '') + ('d' if 'typed' in json.dumps(s['Definition']) else '') + ('e' if 'typed' in json.dumps(s['ExampleSentences']) else '')
def edit(dev, e):
    if e.startswith('unlink'):   # what the user sees: w4's component that isn't w1
        r = V[VER[dev]]('read', dev=D(dev)); w4 = next(x for x in r['entries'] if x['Id'] == IDS['w4'])
        link = next((c for c in w4['Components'] if c['ComponentSenseId']), None)
        if not link: return 'no such link'
        e = f'dellink {link["Id"]}'
    try: V[VER[dev]]('edit', dev=D(dev), name=e, tag='typed', ids=IDS); return None
    except Error as x: return f'{e} refused: ' + str(x).splitlines()[0][:80]
def sync(*devs):
    for d in devs: V[VER[d]]('sync', dev=D(d), server=S)
def headless(): r = V[H]('headless', dev=D('fwh'), project=PROJECT, server=S); return f"{r['crdt']}/{r['fwdata']}"
S = next((a[9:] for a in sys.argv if a.startswith('--server=')), 'new')
only = next((a[7:] for a in sys.argv if a.startswith('--case=')), '')
for mode in [a for a in sys.argv[1:] if not a.startswith('-')]:
    obnlib.ENV['OBN_A'] = mode; obnlib.ENV['OBN_REPEAT'] = mode; H = 'rel' if mode == 'released' else 'new'; V = {n: Version(n) for n in ('rel', 'mid', 'new')}
    for who in ('rel', 'mid', 'new1'):
        for name, (online, offline, later) in CASES.items():
            if only not in name or (name == 'nothing' and who != 'rel'): continue
            for undo in ((False, True) if name in ('nothing', 'online: types into w2', 'offline: moves and adds a meaning', 'later: types into w2') and who == 'rel' else (False,)):
                W = f'{ROOT}/older/{mode}-{who}-{name.replace(" ", "_").replace(":", "")}{"-undo" if undo else ""}'; shutil.rmtree(W, ignore_errors=True); os.makedirs(W); D = lambda d: f'{W}/{d}'
                notes = []
                try:
                    server_load(S, B + f'/server-{H}.copy'); copy(B + f'/fwh-{H}', D('fwh'))
                    for d in VER: copy(B + '/' + VER[d], D(d))
                    for e in online: notes.append(edit(who, e))
                    if online: sync(who)
                    for e in offline: notes.append(edit(who, e))
                    V[H]('fwedit', dev=D('fwh'), what='merge w2 w1'); V[H]('fwedit', dev=D('fwh'), what='combine g2a g1a')
                    first = headless(); sync('rel', 'mid', 'new1', 'new2'); sync('rel', 'mid', 'new1', 'new2')
                    for e in later: notes.append(edit(who, e))
                    if undo:
                        try: V['new']('edit', dev=D('new2'), name='undomerge w2', tag='undo', ids=IDS)
                        except Error as x: notes.append('undo refused: ' + str(x).splitlines()[0][:60])
                    sync('rel', 'mid', 'new1', 'new2'); second = headless(); third = headless(); sync('rel', 'mid', 'new1', 'new2')
                    print(f'== {mode} | {who} | {name}{" | undone" if undo else ""} | syncs {first} {second} {third}' + ('' if third == '0/0' else ' NOT QUIET'), [n for n in notes if n] or '')
                    shown = {d: text(d) for d in VER}
                    for t in dict.fromkeys(shown.values()): print('    ', '/'.join(d for d in VER if shown[d] == t).ljust(18), t)
                    for d in VER: V[VER[d]]('close', dev=D(d))
                    V[H]('close', dev=D('fwh')); bad = []
                    for d in ('new1', 'fwh') if H == 'new' else ('new1',):
                        x = differ(D('new2'), D(d))
                        if x: bad.append((d, x))
                    for d in ('rel', 'mid'):
                        copy(D(d), D(d + '-up')); V['new']('open', dev=D(d + '-up')); V['new']('close', dev=D(d + '-up')); x = differ(D('new2'), D(d + '-up'))
                        if x: bad.append((d + ' updated', x))
                    copy(D('new2'), D('regen')); V['new']('regen', dev=D('regen')); V['new']('close', dev=D('regen')); x = differ(D('new2'), D('regen'))
                    if x: bad.append(('full replay', x))
                    fw = open(D('fwh') + '/fw/shared/shared.fwdata', encoding='utf-8').read()
                    print('      typed in FieldWorks:', fw.count('typed '), '| new, updated, replay, FwHeadless:', 'equal' if not bad else 'DIFFERENT ' + json.dumps(bad, ensure_ascii=False)[:700], flush=True)
                    if not bad: shutil.rmtree(W)
                except Error as x: print(f'== {mode} | {who} | {name} FAILED', str(x)[:1500], flush=True)
    for v in V.values(): v.stop()
