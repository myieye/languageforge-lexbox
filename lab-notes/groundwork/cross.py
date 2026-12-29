#!/usr/bin/env python3
"""cross.py <first> <count> <mode>: random histories in which one project folder is used by FwHeadless builds in turn, each step a process of its own.
mode rollback: today's develop <-> this build. Failed sends and kills only in this build. After such a fault only new words are added until a sync of this
               build has finished, because an older build undoes newer edits of the same words then (upstream issue 2512, which develop has).
mode rollback-any: the same without that restriction, to see what that costs.
mode 180: OLD is #180 alone, so faults everywhere: a merge that it left unfinished is finished by this build, and the other way round.
mode items: only this build with faults everywhere, and apps that also give words list items and delete those again before the next sync (#119).
mode future: this build <-> its next version, apps that write what this build can't read, faults everywhere."""
import os, random, shutil, subprocess, sys, json
OLD = os.environ.get('OLD', '/home/user/wt/groundwork-old'); NEW = os.environ.get('NEW', '/home/user/wt/groundwork')
OUT = os.environ.get('RESULTS_FOLDER', '/tmp/x/ground/cross')
first, count, mode = int(sys.argv[1]), int(sys.argv[2]), sys.argv[3]
def step(d, build, phases, seed, kill='', fresh=False):
    env = dict(os.environ, DIR=d, PHASES=' '.join(phases), SEED=str(seed), FRESH='1' if fresh else '0', TZ='Europe/Vienna')
    if os.path.exists('/root/.dotnet'): env |= dict(DOTNET_ROOT='/root/.dotnet', PATH='/root/.dotnet:' + os.environ['PATH'])
    if kill: env['KILL'] = kill
    with open(f'{d}/log.txt', 'a') as f: f.write(f"== {'old' if build == OLD else 'new'} {' '.join(phases)} {kill} {'fresh' if fresh else ''}\n")
    p = subprocess.run(['timeout', '240', 'dotnet', 'test', '--no-build', f'{build}/backend/Testing/Testing.csproj', '--filter', 'FullyQualifiedName~CrossBuildTests',
        '--logger', 'console;verbosity=detailed'], env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, cwd=build)
    with open(f'{d}/out.txt', 'a') as f: f.write(f'=== {phases}\n{p.stdout}\n')
    killed = 'KILLED' in open(f'{d}/log.txt').read().split('== ')[-1]
    return p.returncode == 0 or killed, killed
def pending(d):
    return any('state.json' in f for r, _, f in os.walk(f'{d}/projects') if r.endswith('pending_merge'))
bad = 0
for seed in range(first, first + count):
    r = random.Random(seed); d = f'{OUT}/{mode}-{seed}'
    shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    ok = True; why = ''; faults = 0; switches = 0
    build = OLD if mode not in ('future', 'items') else NEW; plus = ''
    ok, _ = step(d, build, ['init', 'app', 'app', 'sync'], seed); why = 'init'
    fresh = False
    for i in range(r.randint(4, 7)):
        if not ok: break
        if r.random() < .55:
            switches += 1
            if mode == 'items': pass
            elif mode == 'future': plus = '' if plus else '+'
            else: build = NEW if build == OLD else OLD
        syncs = ['syncok'] if build == OLD and mode != '180' else ['sync', 'sync', 'arrive', 'failsend', 'faillexbox']
        phases = []
        for _ in range(r.randint(2, 6)):
            x = r.random()
            phases.append(r.choice(['app', 'app', 'future'] if mode == 'future' else ['app', 'listitem'] if mode == 'items' else ['app']) if x < .4 else 'fw' if x < .55 else 'harmony' + plus if x < .62 else r.choice(syncs) + plus)
        kill = ''
        if (build == NEW or mode == '180') and r.random() < .5:
            kill = r.choice(['merge', 'send-before', 'send-after', 'http-before', 'http-after']); kill += f":{r.randint(1, 2) if 'send' in kill else r.randint(1, 12)}"
        # a fault in this step comes before the edits of the same step
        f = mode == 'rollback' and (fresh or kill != '' or 'failsend' in phases or 'faillexbox' in phases)
        ok, killed = step(d, build, phases, seed * 100 + i, kill, f); why = f'step {i}'
        faults += killed
        fresh = mode == 'rollback' and (pending(d) or killed)
    if ok: ok, _ = step(d, NEW, ['syncok' + ('+' if mode == 'future' else ''), *(['syncok', 'noitems'] if mode == 'items' else []), 'still' + ('+' if mode == 'future' else ''), 'check' + ('+' if mode == 'future' else '')], 1); why = 'end'
    bad += not ok
    print(seed, 'ok' if ok else f'BAD at {why}', f'switches={switches} kills={faults}', flush=True)
    if ok: shutil.rmtree(d)
print(f'RESULT {mode}: {bad} of {count} bad', flush=True)
