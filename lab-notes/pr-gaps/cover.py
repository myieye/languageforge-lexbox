import subprocess,sys,collections,re
R='/home/user/languageforge-lexbox'
g=lambda *a:subprocess.run(['git','-C',R,*a],capture_output=True).stdout.decode('utf8','replace')
prs=[l.rstrip('\n').split('\t') for l in open('/tmp/run/gap/prs.tsv')]
skip={'149','316','332','349','355'}
heads=[(p[0],p[2]) for p in prs if p[0] not in skip]
trees={}
import functools
@functools.lru_cache(None)
def blob(s): return set(x.strip() for x in g('cat-file','blob',s).split('\n'))
want=[l.split(' ',2) for l in open('/tmp/run/gap/only.txt')]
data=[];files=set()
for h,d,s in want:
    cur=None;add=collections.defaultdict(list)
    for l in g('show','--format=','-U0',h).split('\n'):
        if l.startswith('+++ '): cur=l[6:]
        elif l.startswith('+') and cur and len(l.strip())>22 and not re.search(r'\.po$|verified|snapshot|^lab|harmony|^src/|\.github',cur): add[cur].append(l[1:].strip())
    if add: data.append((h,d,s.strip(),add)); files|=set(add)
files=sorted(files)
def lst(rev):
    o={}
    for i in range(0,len(files),400):
        for l in g('ls-tree','-r',rev,'--',*files[i:i+400]).split('\n'):
            if l: m,p=l.split('\t');o[p]=m.split()[2]
    return o
for n,h in heads+[('LAST','origin/claude/lab-batch25')]: trees[n]=lst(h)
for h,d,s,add in data:
    code={f for f in add if not re.search(r'(?i)test|\.md|\.mdx|stories|Simulat|SyncCheck',f)}
    tot=sum(len(v) for v in add.values())
    def cov(n,fs): return sum(l in blob(trees[n][f]) for f in fs if f in trees[n] for l in add[f])
    t=sum(len(add[f]) for f in code)
    fs=code or set(add); T=t or tot
    last=cov('LAST',fs)
    best=sorted(((cov(n,fs),n) for n,_ in heads),reverse=True)[:3]
    print(f"{h} {'CODE' if code else 'test'} {T} last={last} "+' '.join(f'#{n}:{c}' for c,n in best)+f" | {s[:110]}")
