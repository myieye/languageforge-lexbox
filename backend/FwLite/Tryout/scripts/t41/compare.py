import json,sys,re
o,name=sys.argv[1:3]
def read(n):
    r={}
    for l in open(f'{o}/{n}.txt',encoding='utf8'):
        k,i,j=l.rstrip('\n').split('\t',2); r[k,i]=j
    return r
A,B,S,F=[read(n) for n in('chkA','chkB','srv','fw')]
SKIP={'DeletedAt','CreatedAt','ModifiedAt','SyncId','Order','MaybeId','ValuesAreSynced'}
def clean(x):
    if isinstance(x,dict):
        for a in ('ComplexFormEntryId','VariantEntryId','WsId'):
            if a in x and 'Id' in x: x={**x,'Id':'|'.join(str(x.get(k,'')) for k in ('ComplexFormEntryId','ComponentEntryId','ComponentSenseId','VariantEntryId','MainEntryId','MainSenseId','WsId','Type'))}
        return {k:clean(v) for k,v in x.items() if k not in SKIP}
    return [clean(v) for v in x] if isinstance(x,list) else x
def diff(a,b,p,out):
    if a==b: return
    if isinstance(a,dict) and isinstance(b,dict):
        for k in {**a,**b}: diff(a.get(k),b.get(k),p+'.'+k,out)
    elif isinstance(a,list) and isinstance(b,list) and all(isinstance(x,dict) and 'Id' in x for x in a+b):
        X={x['Id']:x for x in a};Y={x['Id']:x for x in b}
        for k in {**X,**Y}: diff(X.get(k),Y.get(k),p+'['+k[:8]+']',out)
        if X.keys()==Y.keys() and list(X)!=list(Y): out.append(p+' ORDER')
    else: out.append(f'{p}: {json.dumps(a,ensure_ascii=False)[:170]}  |  {json.dumps(b,ensure_ascii=False)[:170]}')
def cmp(a,b,n,clean_=False,skip=()):
    out=[]
    for k in {**a,**b}:
        if k[0] in skip or a.get(k)==b.get(k): continue
        x,y=[json.loads(s) if s else None for s in(a.get(k),b.get(k))]
        if clean_: x,y=clean(x),clean(y)
        diff(x,y,k[0]+' '+k[1][:8],out)
    print(f'{n}: {len(out)} differences'); [print('   ',l) for l in out[:25]]
cmp(A,B,'A / B');cmp(A,S,'A / server');cmp(S,F,'server / FieldWorks',True,('thread','field','domain','pos'))
text='\n'.join(A.values()); led=json.load(open(o+'/ledger.json')); miss=twice=0; over=0
for i,t in enumerate(led):
    c=len(re.findall(t['t'],text))
    if c==1: continue
    later=[x for x in led[i+1:] if x.get('e')==t.get('e') and x['fid']==t['fid']]
    if c==0:
        if any(t['t'] in (x.get('before') or '') and t['t'] not in (x.get('after') or x['text']) for x in later): over+=1; continue
        why=t.get('gone') or ''; near=[x['t']+' '+x['how'] for x in led if x is not t and x.get('e')==t.get('e') and x['fid']==t['fid'] and x.get('nth')==t.get('nth') and abs(x['at']-t['at'])<200000]
        miss+=1; print('  MISSING',json.dumps({k:v for k,v in t.items() if k not in('before','after')},ensure_ascii=False),'WHY',why,'NEAR',near)
    else: twice+=1; print('  TWICE' if c==2 else f'  {c} TIMES',t['t'],t['fid'],t['how'],t.get('gone',''))
print(f'{name}: {len(led)} texts typed, {over} typed over, {miss} missing, {twice} more than once; entries {sum(k[0]=="entry" for k in A)}')
