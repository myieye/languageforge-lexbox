# greedy choice of commits that differ most from those replayed: features = kinds and pairs of kinds, a new one counts most
import re,itertools,collections,sys
B='/home/user/wt/replays2/'
rows=[l.rstrip('\n').split('\t') for l in open(B+'backend/FwLite/SyncChecks/Replay/elawa-dev-flex.tsv')]
kinds={r[1]:r[2].split(', ') for r in rows}; before={r[1]:r[0] for r in rows}
md=open('/tmp/run/r2/replays-start.md').read()
never=re.findall(r'\b[0-9a-f]{12}\b',md.split('## Never replayed')[1].split('## How to go on')[0])
done=[c for c in kinds if c not in never]
def feats(c):
    k=sorted(set(kinds[c])); f=[(x,) for x in k]
    f+=list(itertools.combinations(k,2)); return f
freq=collections.Counter(f for c in kinds for f in feats(c))
seen=collections.Counter(f for c in done for f in feats(c))
left=list(never); out=[]
def score(c):
    fs=feats(c); s=0
    for f in fs:
        w=1 if len(f)==1 else 0.15
        s+=w/(1+seen[f])**2
    return s/ (1+0.02*len(kinds[c]))
while left:
    b=max(left,key=score); out.append((b,score(b),len(kinds[b]),[k for k in kinds[b] if seen[(k,)]==0])); left.remove(b)
    for f in feats(b): seen[f]+=1
open('/tmp/run/r2/order.txt','w').write('\n'.join(o[0] for o in out))
print(len(kinds),len(done),len(never))
for i,o in enumerate(out):
    if i<12 or i%20==0 or i in range(12): print(i,o[0],round(o[1],2),o[2],o[3])
allk=set(k for c in kinds for k in kinds[c]); dk=set(k for c in done for k in kinds[c])
print(len(allk),len(dk)); print(sorted(allk-dk))
