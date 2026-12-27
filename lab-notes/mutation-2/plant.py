"""plant.py list.py PROJECT FILTER : like round one's prove.py, in wt-mt2: plants each (name,file,old,new), expects red, then checks clean"""
import subprocess,sys,re
R='/home/user/wt-mt2/backend/FwLite/'; muts=eval(open(sys.argv[1]).read()); P,flt=sys.argv[2:4]
def sh(c): return subprocess.run(c,shell=True,cwd=R,capture_output=True,text=True).stdout
def go(n):
    o=sh(f'nice dotnet build {P} -clp:ErrorsOnly')
    if ' error ' in o: print(n,'BUILD',re.findall('error.*',o)[:2]); return
    o=sh(f"timeout 300 dotnet test {P} --no-build --nologo --filter '{flt}'")
    print(n,'|',re.findall(r'(?:Passed|Failed)!.*?Total:\s*\d+',o),[x[:120] for x in re.findall(r'^\s*Failed (\S.*?) \[',o,re.M)][:4],flush=True)
for n,f,a,b in muts:
    s=open(R+f).read(); assert s.count(a)==1,(n,s.count(a))
    open(R+f,'w').write(s.replace(a,b))
    try: go(n)
    finally: open(R+f,'w').write(s)
go('clean')
