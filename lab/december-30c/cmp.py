import sys,collections
def rd(fs):
    d={}
    for f in fs:
        for l in open(f):
            if l[0]=='#': 
                if 'done' not in l: print(f,l.strip())
                continue
            a=l.rstrip('\n').split('\t'); d[a[0]]=a[1:]
    return d
k=sys.argv.index('--'); A=rd(sys.argv[1:k]); B=rd(sys.argv[k+1:])
ks=[x for x in A if x in B]; print(len(A),len(B),len(ks))
def cnt(D):
    c=collections.Counter()
    for x in ks:
        fl=set(f.split('-')[0] if f[:4] in('LOST','BACK') else f.split()[0] for f in D[x][0].split(' ') if f and f[0].isupper() and '(' not in f)
        for f in fl:c[f]+=1
    return c
print('A',dict(cnt(A)));print('B',dict(cnt(B)))
pat=collections.defaultdict(list)
for x in ks:
    fa=set(A[x][0].split());fb=set(B[x][0].split())
    new=fb-fa; gone=fa-fb
    pat[(' '.join(sorted(gone)),' '.join(sorted(new)))].append(x)
for (g,n),v in sorted(pat.items(),key=lambda t:-len(t[1])):
    if g or n: print(len(v),'GONE',g,'| NEW',n,'| eg',min(v,key=len),B[min(v,key=len)][1:3])
rem=collections.defaultdict(list)
for x in ks:
    for f in B[x][0].split():
        if f.startswith(('LOST','LINK','UNE','UNS','REP','THROW','EDIT')): rem[f].append(x)
print('REMAIN in B')
for f,v in rem.items(): print(len(v),f,[ (x,B[x][1]) for x in sorted(v,key=len)[:4]])
