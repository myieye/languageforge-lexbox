# media.py <world>: every picture and recording in the server's data has its file in the FieldWorks project, and the devices' copies are the same bytes
import json,sys,re,os,hashlib,sqlite3
w='/tmp/t30/T/worlds/'+sys.argv[1]; d=open(w+'/out/crdt.json').read(); rows={r['Id']:r['Path'] for r in json.load(open(w+'/fw/lab/files-table.json'))}
h=lambda p:hashlib.md5(open(p,'rb').read()).hexdigest()
uses=set(re.findall(r'sil-media://[^/"]+/([0-9a-f-]{36})',d)); print(len(uses),'files in use')
for i in uses:
    p=rows.get(i); f=p and w+'/fw/lab/'+p
    if not p: print('NO ROW',i); continue
    if not os.path.exists(f): print('NO FILE',i,p); continue
    for a in 'ABC':
        c=sqlite3.connect(f'file:{w}/{a}/projects/lab.sqlite?mode=ro',uri=True)
        for (lp,) in c.execute('select LocalPath from LocalResource where upper(Id)=?',(i.upper(),)):
            lp=lp if os.path.isabs(lp) else f'{w}/{a}/projects/localResourcesCache/{lp}'
            if not os.path.exists(lp): print('LOCAL MISSING',a,p,lp)
            elif h(lp)!=h(f): print('DIFFERENT BYTES',a,p)
