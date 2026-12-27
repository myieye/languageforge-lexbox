#!/usr/bin/env python3
"""run.py DLL ids.txt OUT FILTER [timeout] : runs each mutant in the Stryker-mutated DLL (name.dll) against FwLiteProjectSync.Tests copies ps1, ps2"""
import sys,os,subprocess,shutil,threading,queue,time,json,re
B=os.path.dirname(os.path.abspath(__file__))
dll,ids,out,flt=sys.argv[1:5]; to=int(sys.argv[5]) if len(sys.argv)>5 else 600
testdll=os.environ.get('TESTDLL','FwLiteProjectSync.Tests.dll'); base=os.environ.get('COPIES','ps')
slots=int(os.environ.get('SLOTS','2'))
done=json.load(open(out)) if os.path.exists(out) else {}
q=queue.Queue()
for i in open(ids).read().split():
    if i not in done: q.put(i)
lock=threading.Lock()
def work(n):
    d=f'{B}/{base}{n}'; shutil.copy(dll,f'{d}/{os.path.basename(dll)}')
    open(f'{d}/xunit.runner.json','w').write('{"stopOnFail": true}')
    while True:
        try: i=q.get_nowait()
        except queue.Empty: return
        env=dict(os.environ,STRYKER_MUTANT_ID_CONTROL_VAR='MUT',MUT=i)
        t=time.time()
        for fl in flt.split('||'):
            p=subprocess.Popen(['dotnet','test',testdll,'--filter',fl,'--nologo'],cwd=d,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,start_new_session=True)
            try: o,_=p.communicate(timeout=to); r='survived' if p.returncode==0 and 'Passed!' in o else 'killed'
            except subprocess.TimeoutExpired: os.killpg(p.pid,9); o='';r='timeout'
            f=re.findall(r'^\s*Failed (\S.*?) \[',o,re.M)[:3]
            if r=='killed' and not f: r='error'; f=[re.sub(r'\s+',' ',o)[:900]]
            m=re.search(r'Passed:\s*(\d+)',o)
            if r!='survived': break
        with lock:
            done[i]=dict(r=r,f=f,s=round(time.time()-t),n=m and int(m[1])); json.dump(done,open(out,'w'),indent=0)
            print(i,r,round(time.time()-t),m and m[1],[x[:110] for x in f],flush=True)
ts=[threading.Thread(target=work,args=(n+1,)) for n in range(slots)]
[t.start() for t in ts];[t.join() for t in ts]
