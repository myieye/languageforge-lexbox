# greedy: features from what was edited in the entries; a feature counts by how seldom the replayed commits had it
import json,re,collections
exec(open('/tmp/run/r2/choose.py').read().split('def feats')[0])
C=json.load(open('/tmp/run/r2/content.json'))
ran=open('/tmp/run/r2/ran.txt').read().split()
def bucket(n): return '1' if n==1 else '2-5' if n<6 else '6-30' if n<31 else 'many'
def feats(c):
    d=C.get(c,{'tot':{},'pairs':[]}); f={('k',k):0.3 for k in kinds[c]}
    for k,n in d['tot'].items(): f[('e',k)]=1; f[('n',k,bucket(n))]=0.3
    for p in d['pairs']: f[('p',p)]=0.15
    return f
seen=collections.Counter(f for c in done+ran for f in feats(c))
F={c:feats(c) for c in kinds}
left=[c for c in never if c not in ran]; out=[]
score=lambda c: sum(w/(1+seen[f])**2 for f,w in F[c].items())
for i in range(len(left)):
    b=max(left,key=score); 
    if i%15==0: print(i,b,round(score(b),2),len(F[b]),[f[1] for f in F[b] if f[0]=='e' and seen[f]==0][:5])
    out.append(b); left.remove(b); seen.update(F[b].keys())
open('/tmp/run/r2/order2.txt','w').write('\n'.join(out))
