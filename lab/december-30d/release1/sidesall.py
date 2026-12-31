import json,sys,sqlite3
o,code=sys.argv[1:3]
c,f,r=[json.load(open(f'{o}/{n}.json')) for n in('crdt','fw','replay')]
SKIP={'DeletedAt','CreatedAt','ModifiedAt','SyncId','Order','MaybeId'}
def clean(x):
    if isinstance(x,dict):
        for a in ('ComplexFormEntryId','VariantEntryId','WsId'):
            if a in x and 'Id' in x: x={**x,'Id':'|'.join(str(x.get(k,'')) for k in ('ComplexFormEntryId','ComponentEntryId','ComponentSenseId','VariantEntryId','MainEntryId','MainSenseId','WsId','Type'))}
        return {k:clean(v) for k,v in x.items() if k not in SKIP}
    if isinstance(x,list):
        l=[clean(v) for v in x]
        return l
    return x
def diff(a,b,p,out):
    if a==b:return
    if isinstance(a,dict) and isinstance(b,dict):
        for k in {**a,**b}: diff(a.get(k),b.get(k),p+'.'+k,out)
    elif isinstance(a,list) and isinstance(b,list) and all(isinstance(x,dict) and ('Id' in x) for x in a+b):
        A={x['Id']:x for x in a};B={x['Id']:x for x in b}
        for k in {**A,**B}: diff(A.get(k),B.get(k),p+'['+k[:6]+']',out)
        if A.keys()==B.keys() and list(A)!=list(B): out.append(p+' ORDER')
    else: out.append(f'{p}: {json.dumps(a,ensure_ascii=False)[:160]}  |  {json.dumps(b,ensure_ascii=False)[:160]}')
for n,x in(('replay',r),('fwdata',f)):
    out=[];diff(clean(c),clean(x),'',out);print(f'crdt vs {n}: {len(out)} differences');[print('   ',l) for l in out[:400]]
