import json,subprocess,re,collections,concurrent.futures as c,os
R='repos/myieye/languageforge-lexbox'
out=json.load(open('/tmp/heads.json'))
jobs=[(q[0],q[2],*x) for q,b,n in out for x in b if '/lab-' not in q[2]]
def get(j):
    f=f'/tmp/jl/{j[4]}.log'; os.makedirs('/tmp/jl',exist_ok=True)
    if not os.path.exists(f):
        r=subprocess.run(['gh','api',f'{R}/actions/jobs/{j[4]}/logs'],capture_output=True); open(f,'wb').write(r.stdout)
    t=re.sub(r'\x1b\[[0-9;]*m','',open(f,errors='replace').read())
    s=set()
    for l in t.splitlines():
        m=re.search(r'✘\s+\d+ (\[\w+\] › \S+ › .*?)(?: \(retry #\d+\))? \([\d.]+m?s\)',l)
        if m: s.add(m[1]);continue
        m=re.search(r'Z\s+(?:\[xUnit.*?\]\s+)?Failed ([\w.]+\S*)',l) or re.search(r'\[xUnit[^\]]*\]\s+(\S.*?) \[FAIL\]',l) or re.search(r'Z\s+(?:FAIL|×) +(.*)',l)
        if m: s.add(m[1][:150])
    fl=re.search(r'(\d+) flaky',t); fd=re.search(r'(\d+) failed',t)
    return j,sorted(s),bool(fd),len(t)
with c.ThreadPoolExecutor(12) as e: res=list(e.map(get,jobs))
json.dump(res,open('/tmp/fails.json','w'))
cnt=collections.defaultdict(set)
for j,s,fd,n in res:
    for x in s: cnt[x].add(j[0])
print('SHARED'); 
for x,p in sorted(cnt.items(),key=lambda k:-len(k[1])): 
    if len(p)>1: print(len(p),x[:150],sorted(p))
print('OWN')
for j,s,fd,n in sorted(res,key=lambda r:-r[0][0]):
    own=[x for x in s if len(cnt[x])==1]
    if s or j[3]=='failure': print(j[0],j[1],j[2][:22],j[3],'n=%d'%len(s),[x[:130] for x in own][:8], '' if n>500 else 'NOLOG')
