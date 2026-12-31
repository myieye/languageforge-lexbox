import sys; sys.path.insert(0,'/tmp/run/r2')
import trace as T, why as W
c=sys.argv[1]; x,y=T.pair(c)
for g in sys.argv[2:]:
    f=next((k for k in set(x)|set(y) if k.startswith(g)),g)
    T.dump('A',x,f); T.dump('B',y,f)
    for n,o in(('A',x),('B',y)):
        for i,r in o.items():
            if any(f.encode() in v for v in r['p'].values()): print('  ',n,'referred by',r['c'],i[:8],[k for k,v in r['p'].items() if f.encode() in v],'owner',str(r['owner'])[:8])
