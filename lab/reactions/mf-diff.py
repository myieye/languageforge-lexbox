import sys,re
exec(open('/tmp/run/mf-cmp.py').read().split('o,n=')[0])
o,n=load('/tmp/run/md-cmp-old.txt'),load(sys.argv[1])
def norm(ls):
    # renumber ids in the order of appearance
    m={}
    return [re.sub(r'\b([Wsept])(\d+)|edit(\d+)',lambda x:m.setdefault(x.group(0),re.sub(r'\d','',x.group(0))+'#'+str(len(m))),l) for l in ls]
c=0
for k in n:
    a,b=norm(o[k][1]),norm(n[k][1])
    # order in a line of state doesn't matter
    s=lambda l:' '.join(sorted(re.split(r'[ ()]+',l)))
    i=next((i for i,(x,y) in enumerate(zip(a,b)) if x!=y),None)
    if i is None: continue
    c+=1; print(k,i,len(b),'ORDER ONLY' if [s(x) for x in a]==[s(x) for x in b] else '')
    if len(sys.argv)>2:
        for l in o[k][1][max(0,i-9):i]: print('      ',l[:230])
        print('   old:',o[k][1][i][:300]);print('   new:',n[k][1][i][:300])
print(c)
