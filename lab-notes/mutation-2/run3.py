"""run3.py ids OUT slots capSeconds [firstSlot]: each mutant only with the tests that reach it, in both projects, rarest first. Copies: ps1.. and lc1.."""
import sys,os,subprocess,threading,queue,time,json,re,collections
B='/tmp/x/mut2'; ids,out,slots,cap=sys.argv[1:5]; first=int(sys.argv[5]) if len(sys.argv)>5 else 1
cov=json.load(open(f'{B}/covmap.json')); P={'covS':('ps','FwLiteProjectSync.Tests.dll'),'covL':('lc','LcmCrdt.Tests.dll')}
meth=lambda t:t.split('(')[0]
M={}; [M.update(json.load(open(f))) for f in __import__('glob').glob(f'{B}/hand/*.map')]
HINT={'UnresolvedMedia.cs':'Media','CrdtRepairs.cs':'CrdtRepair','MergedTexts.cs':'MergedTexts|MergeCustom','CustomFieldChanges.cs':'CustomField','ReversalEntryChanges.cs':'Reversal','CrdtFwdataProjectSyncService.cs':'ListItemSync|WritingSystem|SyncSave|VariantSync|CustomFieldSync|ReversalEntrySync'}
def hint(i,m):
    f=M.get(i,['?'])[0]; h=HINT.get(f) or re.sub('^(Create|Edit|Set|Add|Remove|Replace|Update|Move|Reorder)|(Change|Type)?.cs$','',f)
    return 0 if re.search(h,m) else 1
pop=collections.Counter((d,m) for c in cov.values() for d,ts in c.items() for m in {meth(t) for t in ts})
res=json.load(open(out)) if os.path.exists(out) else {}
q=queue.Queue(); lock=threading.Lock()
for i in open(ids).read().split():
    if i in res and res[i]['r'] not in('timeout','error'): continue
    if i not in cov: res[i]=dict(r='uncovered'); continue
    q.put(i)
json.dump(res,open(out,'w'))
def work(n):
    while True:
        try: i=q.get_nowait()
        except queue.Empty: return
        t0=time.time(); r='survived'; f=[]; tot={}
        for d in sorted(cov[i],key=lambda d:min(pop[d,meth(t)] for t in cov[i][d])):
            tm=collections.Counter()
            for t,s in cov[i][d].items(): tm[meth(t)]+=min(s,8)
            ms=sorted(tm,key=lambda m:(hint(i,m),pop[d,m],tm[m])); pick=[];x=0
            for m in ms:
                if x+tm[m]>float(cap) and pick: continue
                pick.append(m);x+=tm[m]
                if len(pick)>150: break
            tot[d]=f'{len(pick)}/{len(ms)}'
            c,dll=P[d]; cwd=f'{B}/{c}{n}'
            open(cwd+'/xunit.runner.json','w').write('{"stopOnFail": true, "maxParallelThreads": 1}')
            fl='|'.join('FullyQualifiedName~'+m.split('.Tests.',1)[1] for m in pick)
            p=subprocess.Popen(['dotnet','test',dll,'--filter',fl,'--nologo'],cwd=cwd,env=dict(os.environ,MUT=i),stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,start_new_session=True)
            try: o,_=p.communicate(timeout=400); r='survived' if p.returncode==0 and 'Passed!' in o else 'killed'
            except subprocess.TimeoutExpired: os.killpg(p.pid,9);o='';r='timeout'
            f=(re.findall(r'^\s*Failed (\S.*?) \[',o,re.M) or re.findall(r'\]\s+(\S.*?) \[FAIL\]',o))[:2]
            if r=='killed' and not f: r='error'; f=[o[-600:]]
            if r!='survived': break
        with lock:
            res[i]=dict(r=r,f=f,s=round(time.time()-t0),n=tot); json.dump(res,open(out,'w'),indent=0); print(i,r,round(time.time()-t0),tot,[y.split('.Tests.')[-1][:100] for y in f],flush=True)
ts=[threading.Thread(target=work,args=(k,)) for k in range(first,first+int(slots))]
[t.start() for t in ts];[t.join() for t in ts]
