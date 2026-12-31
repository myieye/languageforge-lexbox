import json,sys
a,b=[json.load(open(x)) for x in sys.argv[1:3]]
def ids(o): return {x.get('id') or x.get('wsId') or json.dumps(x)[:60]:x for x in o} if isinstance(o,list) else o
o=[]
def go(x,y,p):
    if x==y: return
    if isinstance(x,list) and isinstance(y,list) and x and y and isinstance(x[0],dict): 
        if len(x)==len(y): 
            for i,(m,n) in enumerate(zip(x,y)): go(m,n,p+f'[{i}]')
            return
        x,y=ids(x),ids(y)
    if isinstance(x,dict) and isinstance(y,dict):
        for k in sorted(set(x)|set(y)): go(x.get(k,'<none>'),y.get(k,'<none>'),p+'.'+str(k)[:24])
        return
    o.append(f'{p}: {json.dumps(x,ensure_ascii=False)[:120]} -> {json.dumps(y,ensure_ascii=False)[:120]}')
go(a,b,''); print('api SAME' if not o else f'api {len(o)} differences'); [print('   ',x) for x in o[:12]]
