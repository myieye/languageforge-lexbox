"""prove.py list.py PROJECT FILTER : plants each (name,file,old,new) in muttests, expects a red test"""
import subprocess,sys,re,os
R='/home/user/wt/muttests/backend/FwLite/'
muts=eval(open(sys.argv[1]).read()); proj,flt=sys.argv[2:4]
def sh(c): return subprocess.run(c,shell=True,cwd=R,capture_output=True,text=True).stdout
P=f'{proj}/{proj}.csproj'
for n,f,a,b,*c in muts:
    p=R+f; s=open(p).read(); k=c[0] if c else 1
    assert s.count(a)>=1,n
    open(p,'w').write(s.replace(a,b,k))
    try:
        o=sh(f'dotnet build {P} -clp:ErrorsOnly -nodeReuse:false')
        if 'error' in o: print(n,'BUILD ERROR',re.findall('error.*',o)[:2]);continue
        o=sh(f"dotnet test {P} --no-build --nologo --filter '{flt}'")
        print(n,'|',re.findall(r'(?:Passed|Failed)!.*?Total:\s*\d+',o),[x[:130] for x in re.findall(r'^\s*Failed (\S.*?) \[',o,re.M)],flush=True)
    finally: open(p,'w').write(s)
o=sh(f'dotnet build {P} -clp:ErrorsOnly -nodeReuse:false')
print('clean',re.findall(r'(?:Passed|Failed)!.*?Total:\s*\d+',sh(f"dotnet test {P} --no-build --nologo --filter '{flt}'")))
