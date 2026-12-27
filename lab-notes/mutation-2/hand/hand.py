"""hand.py LIST.py ROOT : plants switchable mutants where Stryker gave up (its safe mode removes all mutants of a method).
LIST.py: {file: [(old, new)]}; '§' in new becomes M.Is(id), each § its own mutant. Writes ids to LIST.ids and LIST.map"""
import sys,re,json
lst,root=sys.argv[1:3]; muts=eval(open(lst).read()); base=int(sys.argv[3]) if len(sys.argv)>3 else 90000
n=base; ids=[]; mp={}
for f,items in muts.items():
    p=root+'/'+f; s=open(p,encoding='utf-8-sig').read()
    ns=re.search(r'^namespace [\w.]+;',s,re.M)[0].split()[1][:-1]
    for old,new in items:
        c=s.count(old)
        if c!=1: print('!!',c,f,old[:100]); continue
        out=''
        for part in re.split('(§)',new):
            if part=='§': n+=1; ids.append(str(n)); mp[n]=[f.split('/')[-1],old[:150],new[:220]]; out+=f'M.Is({n})'
            else: out+=part
        s=s.replace(old,out)
    s+=f'\nfile static class M {{ private static readonly string? V = System.Environment.GetEnvironmentVariable("MUT"); public static bool Is(int n) => V == n.ToString(); }}\n'
    open(p,'w').write(s)
open(lst.replace('.py','.ids'),'w').write('\n'.join(ids)); json.dump(mp,open(lst.replace('.py','.map'),'w'),indent=0,ensure_ascii=False); print(len(ids))
