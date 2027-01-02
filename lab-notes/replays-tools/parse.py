import re,sys,glob
known=set(re.findall(r'"([0-9a-f]{12})", \d',open('/home/user/wt/replays2/backend/FwLite/SyncChecks/Replay/ReplayKnownFailures.cs').read()))
res={}
for f in sorted(glob.glob('/tmp/run/r2/[bc][0-9]*.log')):
    cur=None
    for l in open(f,errors='replace'):
        m=re.match(r'\s+(Passed|Failed) SyncChecks\.\S+\(before: "\w+", after: "(\w+)"\)',l)
        if m: cur=m[2]; res[cur]=[m[1],'',[],f]; continue
        if cur and l.startswith(' Findings:'): res[cur][1]=l[10:].strip()
        elif cur and l.startswith('   ') and 'at SyncChecks' not in l and 'at ' not in l[:8]: res[cur][2].append(l.rstrip()[:400])
if __name__=='__main__':
    n=len(res); print('ran',n,'clean',sum(1 for r in res.values() if r[1]=='' and r[0]=='Passed'))
    for c,(s,fi,d,f) in res.items():
        if (s=='Failed' or fi) and (len(sys.argv)<2 or c in sys.argv[1:]):
            print(c,s,fi[:900]); 
            if len(sys.argv)>1: print('\n'.join(d[:60]))
