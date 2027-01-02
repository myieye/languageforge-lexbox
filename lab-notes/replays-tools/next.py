# next batch: 4 per test class, so that the four threads stay busy
import sys,os
rows=[l.split('\t')[1] for l in open('/home/user/wt/replays2/backend/FwLite/SyncChecks/Replay/elawa-dev-flex.tsv')]
part={c:i%4 for i,c in enumerate(rows)}
ran=open('/tmp/run/r2/ran.txt').read().split(); f='/tmp/run/r2/order2.txt'
order=open(f if os.path.exists(f) else '/tmp/run/r2/order.txt').read().split()
q=[c for c in order if c not in ran]; n=int(sys.argv[1]); out=[]
for p in range(4): out+=[c for c in q if part[c]==p][:n]
open('/tmp/run/r2/ran.txt','a').write('\n'+' '.join(out)); print(*out)
