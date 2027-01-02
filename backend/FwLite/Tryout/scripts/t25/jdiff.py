import sqlite3,json,sys,collections
def norm(o):
    if isinstance(o,dict): return {k.lower():norm(v) for k,v in sorted(o.items(),key=lambda x:x[0].lower()) if v is not None}
    if isinstance(o,list): return [norm(x) for x in o]
    return o
w=sys.argv[1]; D={}
for d in ['A','B']:
    c=sqlite3.connect(f'/scratch/t25/worlds/{w}/{d}/lab.sqlite'); D[d]={(r[0],r[1]):(r[2],r[3]) for r in c.execute('select CommitId,"Index",Change,AuthoredModelVersion from ChangeEntities')}
cnt=collections.Counter()
types=collections.Counter()
for k,(x,v) in D['A'].items():
    if k not in D['B']: cnt['missing']+=1; continue
    y,v2=D['B'][k]; a,b=norm(json.loads(x)),norm(json.loads(y)); t=a.get('$type'); types[t]+=1
    if v!=v2: cnt['version '+t]+=1
    if a!=b:
        ks=[z for z in set(a)|set(b) if a.get(z)!=b.get(z)]; key=t+' '+','.join(ks); cnt[key]+=1
        if cnt[key]==1: print(key,str({z:a.get(z) for z in ks})[:300],'||',str({z:b.get(z) for z in ks})[:300])
print(cnt); print(len(types),sorted(types))
