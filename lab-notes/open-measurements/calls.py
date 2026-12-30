import json,sys
for l in open(sys.argv[1]):
    r=json.loads(l)
for ph in sys.argv[2:] or ['cold','warm']:
    p=r[ph]; print('==',ph,'words at',p['words'],'open',p['open']); 
    for k in('calls','openCalls'):
        print(' --',k); pend=[]
        for t,n,k2,a in p[k]:
            if k2=='call': pend.append([n,t,a,None])
            else:
                for q in pend:
                    if q[0]==n and q[3] is None: q[3]=t; break
        for n,t,a,e in pend: print(f'  {t:6} -> {e if e is not None else "?":>6}  {n} {a[:110]}')
