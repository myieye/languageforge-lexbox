#!/usr/bin/env python3
"""skipped-at-update.py <first> <count> harmony|sync: today's develop already has changes of a newer app that it skips. Then this build opens the project for the
first time: migration, rebuild to model version 3 and the guard in one. Then the version that can read them.
harmony: develop only stored them (its sync with Lexbox alone). sync: develop also merged with FieldWorks, which loses FieldWorks' data, as described for develop."""
import os, random, shutil, sys
sys.argv = [sys.argv[0], *sys.argv[1:3], 'none', *sys.argv[3:]]
src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'cross.py')).read().split('\nbad = 0')[0]
exec(src)
how = sys.argv[4]
bad = 0
for seed in range(first, first + count):
    d = f'{OUT}/skipped-{how}-{seed}'; shutil.rmtree(d, ignore_errors=True); os.makedirs(d); why = ''
    for i, (build, phases) in enumerate([(OLD, ['init', 'app', 'app', 'sync']), (NEW, ['future'] * 3), (NEW, ['future'] * 5 + ['fw']), (OLD, [how]),
                                         (NEW, ['fw', 'syncstop', 'app', 'syncstop']), (NEW, ['syncok+', 'still+', 'check+'])]):
        ok, _ = step(d, build, phases, seed * 10 + i, fresh=i == 1)
        if not ok: why = f'{phases}'; break
    bad += why != ''
    print(seed, why or 'ok', flush=True)
print(f'RESULT {how}: {bad} of {count} bad')
