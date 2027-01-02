# diff.py <commit> <entry guid prefix...>: what changed in and around these entries
import sys; sys.path.insert(0,'/tmp/run/r2')
import trace as T
c=sys.argv[1]; x,y=T.pair(c); e=sys.argv[2:]
for g in set(x)|set(y):
    p,q=x.get(g),y.get(g); r=p or q
    es=[str(z['entry'])[:8] for z in(p,q) if z]
    if e and not any(i in es for i in e): continue
    if not p or not q: print(g[:8],r['c'],'new' if q else 'gone','entry',es,'owner',str(r['owner'])[:8]); continue
    if p['owner']!=q['owner']: print(g[:8],r['c'],'moved',es)
    for k in sorted(set(p['p'])|set(q['p'])):
        if p['p'].get(k)!=q['p'].get(k): print(g[:8],r['c'],k,'|',T.show(p['p'].get(k,b'-'),x)[:90].replace('\n',''),'|',T.show(q['p'].get(k,b'-'),y)[:90].replace('\n',''),es[-1])
    for k in set(p['order'])|set(q['order']):
        a,b=p['order'].get(k,[]),q['order'].get(k,[])
        if a!=b: print(g[:8],r['c'],k,[i[:8] for i in a],'->',[i[:8] for i in b])
