# media.py <world>: every media id used, and its file on each side, by hash
import json,sys,os,re,sqlite3,hashlib
W='T/worlds/'+sys.argv[1]; h=lambda p: hashlib.md5(open(p,'rb').read()).hexdigest()[:6]+f':{os.path.getsize(p)}' if p and os.path.exists(p) else 'NOFILE'
rows={r['Id']:r for r in json.load(open(W+'/fw/lab/files-table.json'))}
def used(f):
    o={}
    for e in json.load(open(f))['Entries']:
        def walk(x,p):
            if isinstance(x,dict): [walk(v,p+'.'+str(k)) for k,v in x.items()]
            elif isinstance(x,list): [walk(v,f'{p}{i}') for i,v in enumerate(x)]
            elif isinstance(x,str):
                for m in re.findall(r'sil-media://[^/]*/([0-9a-f-]+)',x): o.setdefault(m,[]).append(e['LexemeForm'].get('seh','?')+p)
        walk(e,'')
    return o
C,F=used(W+'/out/crdt.json'),used(W+'/out/fw.json')
loc={}
for d in 'AB':
    c=sqlite3.connect(f'file:{W}/{d}/projects/lab.sqlite?mode=ro',uri=True); loc[d]={i.lower():p for i,p in c.execute('select Id,LocalPath from LocalResource')}
    res={r[0].lower() for r in c.execute("select Id from RemoteResource where DeletedAt is null")}
    print(d,'local',len(loc[d]),'resources',len(res),'files',sum(len(f) for _,_,f in os.walk(f'{W}/{d}/projects')) )
def find(d,p):
    if os.path.exists(p): return p
    for r,_,fs in os.walk(f'{W}/{d}/projects'):
        if os.path.basename(p) in fs and os.path.join(r,os.path.basename(p)).endswith(p): return os.path.join(r,os.path.basename(p))
for i in sorted({*C,*F}):
    fw=h(W+'/fw/lab/'+rows[i]['Path']) if i in rows else 'NOROW'
    dv={d:h(find(d,loc[d][i])) if i in loc[d] else '-' for d in 'AB'}
    bad=[x for x in dv.values() if x!='-' and x!=fw]
    print('BAD ' if bad or i not in F or i not in C or fw in('NOFILE','NOROW') else 'ok  ',i[:8],'fw',fw,dv,(rows.get(i)or{}).get('Path'),'crdt',C.get(i),'' if C.get(i)==F.get(i) else 'FW '+str(F.get(i)))
for r in rows.values():
    if r['Id'] not in C and r['Id'] not in F: print('unused',r['Id'][:8],r['Path'],r['Revision'])
