import re
def load(p):
    d={};k=None
    for l in open(p):
        m=re.match(r'(ok|LOST) (\d+) (\d+) (\w+) (\w+)',l)
        if m: k=m.group(2,3,4,5); d[k]=[m.group(1)+(l.split(': ',1)[1][60:110] if m.group(1)=='LOST' else ''),[]]
        elif k: d[k][1].append(l.strip())
    return d
o,n=load('/tmp/run/md-cmp-old.txt'),load('/tmp/run/md-cmp-new.txt')
for k in n:
    if k not in o: continue
    a,b=o[k],n[k]; i=next((i for i,(x,y) in enumerate(zip(a[1],b[1])) if x!=y),None)
    if a[0]!='ok' or b[0]!='ok' or i is not None: print(k,'old',a[0].strip(),'| new',b[0].strip(),'| first difference',i,'of',len(b[1]))
    if a[0]!='ok' or b[0]!='ok':
        if i is not None: print('   old:',a[1][i][:200]); print('   new:',b[1][i][:200])
print(len(o),len(n))
