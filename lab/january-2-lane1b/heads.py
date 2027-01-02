import json,subprocess,concurrent.futures as c
R='repos/myieye/languageforge-lexbox'
def api(p): return json.loads(subprocess.run(['gh','api',p],capture_output=True,text=True).stdout or '{}')
prs=[]
for p in range(1,8):
    x=api(f'{R}/pulls?state=open&per_page=100&page={p}')
    if not x: break
    prs+=[(q['number'],q['head']['sha'],q['head']['ref'],q['title']) for q in x]
def chk(q):
    r=api(f'{R}/commits/{q[1]}/check-runs?per_page=100')
    bad=[(x['name'],x['conclusion'],x['details_url'].split('/')[-1]) for x in r.get('check_runs',[]) if x['conclusion'] in('failure','cancelled','timed_out')]
    return q,bad,len(r.get('check_runs',[]))
out=[]
with c.ThreadPoolExecutor(8) as e: out=list(e.map(chk,prs))
json.dump(out,open('/tmp/heads.json','w'))
print(len(prs),'open;',sum(1 for o in out if not o[1] and o[2]),'clean;',sum(1 for o in out if not o[2]),'no checks')
for q,b,n in sorted(out,key=lambda o:-o[0][0]):
    if b: print(q[0],q[2],[(x[0][:30],x[1]) for x in b])
