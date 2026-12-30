import json,sys,collections
p=json.load(open(sys.argv[1])); n={x['id']:x for x in p['nodes']}; par={}
for x in p['nodes']:
    for c in x.get('children',[]): par[c]=x['id']
self=collections.Counter()
for s,d in zip(p['samples'],p['timeDeltas']): self[s]+=d
tot=collections.Counter(); sf=collections.Counter()
def nm(x): f=x['callFrame']; return f"{f['functionName'] or '(anon)'} {f['url'].split('/')[-1]}:{f['lineNumber']+1}"
for i,d in self.items():
    sf[nm(n[i])]+=d; seen=set(); j=i
    while j:
        k=nm(n[j]); 
        if k not in seen: tot[k]+=d; seen.add(k)
        j=par.get(j)
a=sum(v for k,v in self.items()); idle=sum(v for k,v in sf.items() if k.startswith(('(idle)','(program)')))
print('busy ms',(a-idle)/1000)
N=int(sys.argv[2]) if len(sys.argv)>2 else 25
print('-- self'); [print(f'{v/1000:8.0f} {k}') for k,v in sf.most_common(N) if not k.startswith('(idle)')]
print('-- total'); [print(f'{v/1000:8.0f} {k}') for k,v in tot.most_common(N*4)]
