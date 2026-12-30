import re,sys,glob,collections
def rd(gs):
    d=collections.defaultdict(set)
    for g in gs:
        for f in glob.glob(g):
            for l in open(f):
                a=l.rstrip('\n').split('\t')
                d[a[1]].add(re.sub(r'\b\d{1,4}\b(?= (main|citation|other)|[ .])','N',a[2]))
    return d
O=sys.path[0]+'/out/'
i=sys.argv.index('--'); A=rd([O+x for x in sys.argv[1:i]]); B=rd([O+x for x in sys.argv[i+1:]])
same=0
for c in sorted(A):
    x=A[c]-B[c]; y=B[c]-A[c]
    if not x and not y: same+=1; continue
    print(c,'| only first',len(x),sorted(x)[:3],'| only second',len(y),sorted(y)[:3])
print('cases',len(A),'same',same)
