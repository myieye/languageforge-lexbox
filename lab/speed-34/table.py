import json,sys,statistics as st,collections
tag=sys.argv[1]; d=collections.defaultdict(lambda:collections.defaultdict(list))
for b in ('dev','new'):
  try: lines=open(f'/tmp/run/r34/out/{tag}-{b}.jsonl')
  except: continue
  for l in lines:
    try:x=json.loads(l)
    except: continue
    if 'op' in x and 'ms' in x: d[x['op']][b].append((x['ms'],x.get('cpu',x.get('peakMb'))))
    elif 'error' in x: d[x['op']][b].append((x['error'][:60],None))
f=lambda v:(f"{st.median([a for a,_ in v]):.0f} ({min(a for a,_ in v):.0f}-{max(a for a,_ in v):.0f}) cpu {st.median([c for _,c in v if c is not None] or [0]):.0f}" if v and not isinstance(v[0][0],str) else str(v[:1]))
for op,v in d.items():
  m=lambda b:st.median([a for a,_ in v[b]]) if v[b] and not isinstance(v[b][0][0],str) else 0
  flag='  <<<' if m('new')>1000 or (v['dev'] and m('new')-m('dev')>60) else ''
  if len(sys.argv)<3 or flag: print(f"{op:52.52} | {f(v['dev']):34} | {f(v['new']):34}{flag}")
