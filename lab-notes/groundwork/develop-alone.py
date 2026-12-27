#!/usr/bin/env python3
"""develop-alone.py <first> <count>: control. Develop is killed right after sending a merge, FieldWorks edits the word that it got, develop syncs again. No other build takes part."""
import os, shutil, sys
sys.argv = [*sys.argv[:3], 'none']
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'cross.py')).read().split('\nbad = 0')[0])
bad = 0
for seed in range(first, first + count):
    d = f'{OUT}/develop-{seed}'; shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    step(d, OLD, ['init', 'app'], seed, fresh=True); step(d, OLD, ['sync'], seed, 'send-after:1')
    ok, _ = step(d, OLD, ['fwnewest', 'sync', 'sync', 'check'], seed)
    bad += not ok; print(seed, 'ok' if ok else 'BAD', flush=True)
print(f'RESULT develop alone: {bad} of {count} bad')
