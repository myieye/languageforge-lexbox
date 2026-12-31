"""table.py <tag> [build ...]: medians over the runs, spread and ratio. Processor time is the better evidence on a shared machine."""
import json,sys,os,statistics as st
tag=sys.argv[1]; bs=sys.argv[2:] or ['dev','ours']; d=os.path.dirname(os.path.abspath(__file__))+'/out/'
data={}; ops=[]
for b in bs:
    for l in open(f'{d}{tag}-{b}.jsonl'):
        if not l.startswith('{'): print('??',b,l[:200].rstrip()); continue
        r=json.loads(l)
        if 'op' not in r: continue
        if r['op'] not in ops: ops.append(r['op'])
        if 'error' in r: print('!!',b,r['op'],r['error'][:120]); continue
        data.setdefault((b,r['op']),[]).append(r)
print('| | '+' | '.join(f'{b}, ms | {b}, processor ms' for b in bs)+' | ratio | ratio processor |'); print('|'+' --- |'*(len(bs)*2+3))
for o in ops:
    c=[];m=[];p=[]
    for b in bs:
        rs=data.get((b,o))
        if not rs: c+=['',''];m.append(None);p.append(None);continue
        ms=[r['ms'] for r in rs]; cp=[r.get('cpu',0) for r in rs]; x=st.median(ms); y=st.median(cp); m.append(x);p.append(y)
        f=lambda v:f'{v:.0f}' if v>=20 else f'{v:.1f}'
        c.append(f'{f(x)} ({f(min(r.get("min",r["ms"]) for r in rs))}–{f(max(ms))})'); c.append(f(y) if 'cpu' in rs[0] else f"peak {st.median([r['peakMb'] for r in rs]):.0f} MB, file {rs[0]['dbMb']} MB")
    q=lambda v:f'{v[-1]/v[0]:.2f}' if len(v)>1 and v[0] and v[-1] else ''
    print(f'| {o} | '+' | '.join(c)+f' | {q(m)} | {q(p)} |')
