#!/usr/bin/env python3
"""Explains every difference between this branch and the combined branch, line by line, for the files that release 2 touches.
usage: compare.py <base> <branch> <combined> <prs.tsv> [path prefix]
prs.tsv: number, state, branch, head, base, title. Each line of the combined branch is traced to the commit that wrote it (git blame),
and that to the smallest pull request that holds the commit.
  LOST  the commit is in this branch, the line isn't
  JOIN  the commit is in no pull request, only on the combined branch: read it
  #n    belongs to a pull request that is out
  DEL   only this branch has the lines
"""
import subprocess,sys,re,collections,concurrent.futures as cf
base,me,X,tsv=sys.argv[1:5]; pre=sys.argv[5:] 
def g(*a): return subprocess.run(['git',*a],capture_output=True,text=True,errors='replace').stdout
mine=set(g('rev-list',me).split())
owner={}
prs=[]
for l in open(tsv):
    n,st,ref,sha,b,title=l.rstrip('\n').split('\t')
    if st!='open' or ref in('claude/everything',) or ref.startswith('claude/lab-') : continue
    r=g('rev-list',sha,'^'+me,'^origin/develop').split()
    if r: prs.append((len(r),int(n),r))
for c,n,r in sorted(prs):
    if c>900: continue
    for s in r: owner.setdefault(s,n)
skip=re.compile(r'(^backend/harmony/|^lab|\.po$|\.verified\.|\.sqlite$|\.Designer\.cs$|ModelSnapshot\.cs$|pnpm-lock|^\.github|generated-types|\.png$|\.webp$)')
touched=set(g('diff','--name-only',base,me).split('\n'))
files=[f for f in g('diff','--name-only',me,X,'--',*pre).split('\n') if f in touched and not skip.search(f)]
def one(f):
    out=[]
    d=g('diff','-U0','--ignore-all-space','--no-renames',me,X,'--',f)
    hs=[];cur=None
    for l in d.split('\n'):
        m=re.match(r'@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@',l)
        if m: cur=[int(m[3]),int(m[4]) if m[4] is not None else 1,[],[]]; hs.append(cur)
        elif cur is not None and l.startswith('-'): cur[2].append(l[1:])
        elif cur is not None and l.startswith('+'): cur[3].append(l[1:])
    if not hs: return f,out
    bl={}
    if any(h[1] for h in hs):
        b=g('blame','-s','-l','-w','--abbrev=40',X,'--',f).split('\n')
        for i,l in enumerate(b,1): bl[i]=l.split(' ')[0].lstrip('^')
    for s,n,rem,add in hs:
        if not n: 
            if any(x.strip() for x in rem): out.append(('DEL',f'{s}',rem,[]))
            continue
        cs=collections.defaultdict(list)
        for i in range(n):
            t=add[i] if i<len(add) else ''
            if not re.search(r'\w',t): continue
            c=bl.get(s+i,'?')
            k='LOST' if c in mine else ('#%d'%owner[c] if c in owner else 'JOIN '+c[:9])
            cs[k].append((s+i,t))
        out.append(('/'.join(sorted(cs)) or 'ws',str(s),rem,cs))
    return f,out
tot=collections.Counter()
with cf.ThreadPoolExecutor(3) as ex: res=list(ex.map(one,files))
for f,out in res:
    if not out: continue
    print('\n##',f)
    for k,s,rem,cs in out:
        if k=='DEL':
            tot['DEL']+=len(rem); print(f'DEL @{s}: {len(rem)} | '+' ⏎ '.join(x.strip() for x in rem)[:260]); continue
        for kk,ls in (cs or {}).items():
            tot[kk.split()[0]]+=len(ls)
            if kk[0]=='#': print(f'{kk} @{s}: {len(ls)} (replaces {len(rem)})')
            else: print(f'{kk} @{s} (replaces {len(rem)}):\n'+'\n'.join('   + '+t.strip()[:230] for _,t in ls))
print('\nTOTAL',dict(tot.most_common(60)))
