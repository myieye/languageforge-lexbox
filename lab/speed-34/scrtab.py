import json,statistics as st,sys
d={}
for k in ('crdt','fw'):
  for b in ('dev','new'):
    try:
      for l in open(f'/tmp/run/r34/out/screen-{k}-{b}.jsonl'):
        r=json.loads(l)
        for n,v in r.items():
          if isinstance(v,dict) and 'ms' in v: d.setdefault((k,n),{}).setdefault(b,[]).append(v['ms'])
    except FileNotFoundError: pass
f=lambda v:f"{round(st.median(v))} ({min(v)}-{max(v)})" if v else '-'
for (k,n),v in d.items():
  a,b=v.get('dev',[]),v.get('new',[]); m=lambda x:st.median(x) if x else 0
  print(k.ljust(4),n[:38].ljust(38),f(a).ljust(20),f(b).ljust(20),'<<<' if b and (m(b)>1000 or (a and m(b)-m(a)>300)) else '')
