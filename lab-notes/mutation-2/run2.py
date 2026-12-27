"""run2.py DLL ids OUT slots capSeconds : each mutant only with the tests that reach it (cov.json), rarest tests first"""
import sys,os,subprocess,shutil,threading,queue,time,json,re,collections
B='/tmp/x/mut2'; dll,ids,out,slots,cap=sys.argv[1:6]; cov=json.load(open(f'{B}/cov.json'))
pop=collections.Counter(re.split(r'[(]',t)[0] for c in cov.values() for t in {re.split(r'[(]',t)[0] for t in c})
res=json.load(open(out)) if os.path.exists(out) else {}
q=queue.Queue(); lock=threading.Lock()
for i in open(ids).read().split():
    if i in res: continue
    if i not in cov: res[i]=dict(r='uncovered'); continue
    q.put(i)
json.dump(res,open(out,'w'))
def work(n):
    d=f'{B}/ps{n}'; shutil.copy(dll,d); open(d+'/xunit.runner.json','w').write('{"stopOnFail": true}')
    while True:
        try: i=q.get_nowait()
        except queue.Empty: return
        tm=collections.Counter()
        for t,s in cov[i].items(): tm[t.split('(')[0]]+=min(s,8)
        ms=sorted(tm,key=lambda m:(pop[m],tm[m])); pick=[];tot=0
        for m in ms:
            if tot+tm[m]>float(cap) and pick: continue
            pick.append(m);tot+=tm[m]
        fl='|'.join('FullyQualifiedName~'+m.split('.Tests.')[1] for m in pick); t0=time.time()
        p=subprocess.Popen(['dotnet','test','FwLiteProjectSync.Tests.dll','--filter',fl,'--nologo'],cwd=d,env=dict(os.environ,MUT=i),stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,start_new_session=True)
        try: o,_=p.communicate(timeout=400); r='survived' if p.returncode==0 and 'Passed!' in o else 'killed'
        except subprocess.TimeoutExpired: os.killpg(p.pid,9);o='';r='timeout'
        f=re.findall(r'^\s*Failed (\S.*?) \[',o,re.M)[:2]
        if r=='killed' and not f: r='error'; f=[o[-600:]]
        with lock:
            res[i]=dict(r=r,f=f,s=round(time.time()-t0),n=len(pick),of=len(ms)); json.dump(res,open(out,'w'),indent=0); print(i,r,round(time.time()-t0),f'{len(pick)}/{len(ms)}',[x[27:110] for x in f],flush=True)
ts=[threading.Thread(target=work,args=(k+1,)) for k in range(int(slots))]
[t.start() for t in ts];[t.join() for t in ts]
