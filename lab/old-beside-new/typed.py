"""which typed texts aren't on anything alive in the end, per cell: read from the files that matrix.py left"""
from obnlib import *
import glob
src = open('/tmp/run/obn/matrix.py').read(); g = {}; exec(src[src.index('OFFLINE = {'):src.index('V = {n')], g)
TEXT = 'note gloss definition litmeaning citation example newexample newsense newword lexeme comment reply customtext'.split()
WORD = {}
for j in sorted(glob.glob(ROOT + '/*.json')):
    d = json.load(open(j)); w = j[:-5]
    if not os.path.exists(w + '/new1'): continue
    s = snapshots(w + '/new1'); dead = {i: e.get('Obj', e) for i, (t, e) in s.items() if e.get('Obj', e).get('DeletedAt')}
    alive = json.dumps([e for i, (t, e) in s.items() if i not in dead], ensure_ascii=False); out = []; failed = {tuple(x.split(':')[0].split(' ', 1)) for x in d['failedEdits']}
    history = json.dumps(list(changes(w + '/new1').values()), ensure_ascii=False)
    for r, S in ((1, g['DELETES'] if 'deletes' in d['name'] else g['OFFLINE']), (2, g['LATER'])):
        for dev, es in S.items():
            for n, e in enumerate(es):
                t = f'{dev}-{r}-{n} '
                if e.split()[0] not in TEXT or (dev, e) in failed or t in alive: continue
                if t not in history: continue
                on = [f"{'merged ' if x.get('Merged') else 'deleted '}{s[i][0]}" for i, x in dead.items() if t in json.dumps(x, ensure_ascii=False)]
                # overwritten by a later edit of the same field, or gone with something that somebody deleted
                out.append(f'{t}{e} ({on[0] if on else "overwritten"})')
    print(d['name'], '|', '; '.join(out) or 'nothing')
