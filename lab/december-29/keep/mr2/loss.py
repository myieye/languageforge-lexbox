import sys,re
for f in('merge','merge-B-first','merge-combine'):
    g,n=[],[]
    for l in open('/tmp/run/mr2-loss-%s.txt'%f):
        if re.search('OwningFlid|ClassID|OwnOrd|DateCreated',l): continue
        t=l[6:].strip()
        (g if l.startswith('GONE') else n if l.startswith('NEW') else []).append(t)
    k=lambda t:re.sub(r'^\S*?([^./ ]*(\[|=| <-|->|$))',r'\1',t)
    pool=[k(x) for x in n]; no=[]
    for x in g:
        if k(x) in pool: pool.remove(k(x))
        else: no.append(x)
    print(f,'not back on the word:',len(g),'nowhere:',len(no)); print('   ',no)
