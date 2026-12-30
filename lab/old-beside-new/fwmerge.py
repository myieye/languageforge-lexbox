#!/usr/bin/env python3
"""Somebody merges two words in FieldWorks. The server is new already, people still have the released app or mid."""
import matrix as M
from obnlib import *
B, IDS = M.B, M.IDS
V = M.V; VERSION = M.VERSION
W = ROOT + '/fwmerge'; shutil.rmtree(W, ignore_errors=True); os.makedirs(W)
S = next((a[9:] for a in sys.argv if a.startswith('--server=')), 'new')
def run(label, headless, base, devs, server, copyof):
    print('==', label); D = lambda d: f'{W}/{label.split()[0]}-{d}'
    server_load(server, B + '/' + copyof); copy(B + '/' + base, D('fwh'))
    for d in devs: V[VERSION[d]]('download', dev=D(d), project=PROJECT, server=server)
    v = V[headless]; v('fwedit', dev=D('fwh'), what='merge w2 w1'); v('fwedit', dev=D('fwh'), what='note w3')
    print('  sync after the merge in FieldWorks', v('headless', dev=D('fwh'), project=PROJECT, server=server))
    for d in devs:
        V[VERSION[d]]('sync', dev=D(d), server=server); r = V[VERSION[d]]('read', dev=D(d))
        print('  ', d, 'shows', [(e['LexemeForm'].get('seh'), [x['Gloss'].get('en') for x in e['Senses']]) for e in r['entries'] if e['LexemeForm'].get('seh') in ('w1', 'w2')])
        for e in ('note w2', 'gloss g2a', 'newsense w2', 'newexample g2b', 'comment Entry w2'):
            try: V[VERSION[d]]('edit', dev=D(d), name=e, tag=f'{d}-{e.split()[0]}', ids=IDS)
            except Error as x: print('     ', d, 'refuses', e, '-', str(x).splitlines()[0][:120])
    for _ in range(2):
        for d in devs: V[VERSION[d]]('sync', dev=D(d), server=server)
    for _ in range(2): print('  sync', v('headless', dev=D('fwh'), project=PROJECT, server=server))
    v('close', dev=D('fwh'))
    for d in devs: V[VERSION[d]]('sync', dev=D(d), server=server); V[VERSION[d]]('close', dev=D(d))
    s = snapshots(D(devs[-1])); fw = open(D('fwh') + '/fw/shared/shared.fwdata', encoding='utf-8').read()
    for d in devs:
        for e in ('note', 'gloss', 'newsense', 'newexample', 'comment'):
            t = f'{d}-{e} '; at = [f"{k} {'deleted' if x.get('Obj', x).get('DeletedAt') else 'alive'}" for k, x in s.values() if t in json.dumps(x, ensure_ascii=False)]
            print('    ', t, at, 'in FieldWorks' if t in fw else 'not in FieldWorks')
    return D
D = run('newserver: the server is new', 'new', 'fwh-new', ['rel', 'mid', 'new2', 'new1'], S, 'server-new.copy')
for d in ('rel', 'mid'):
    copy(D(d), D(d) + '-up'); V['new']('open', dev=D(d) + '-up'); V['new']('close', dev=D(d) + '-up'); print('  ', d, 'updated <> new', differ(D('new1'), D(d) + '-up'))
run('oldserver: today', 'rel', 'fwh-rel', ['rel', 'mid'], 'rel', 'server-rel.copy')
