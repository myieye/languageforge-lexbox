# every picture and recording in use has its file at the server and on the devices that have it, with the same bytes
import json,re,os,hashlib,sqlite3
w='/tmp/run/h41/T/worlds/hour';rows={r['Id']:r['Path'] for r in json.load(open(w+'/fw/lab/files-table.json'))};o=os.environ
h=lambda p:hashlib.md5(open(p,'rb').read()).hexdigest()
for d in 'AB':
    c=sqlite3.connect(f'file:{w}/{d}/lab.sqlite?mode=ro',uri=True);n=bad=0
    for i,lp in c.execute('select Id,LocalPath from LocalResource'):
        n+=1;lp=lp if os.path.isabs(lp) else next((x for x in (f'{w}/{d}/localResourcesCache/{lp}',f'{w}/{d}/{lp}') if os.path.exists(x)),lp);p=rows.get(i.lower())
        if not os.path.exists(lp): print(d,'local file missing',lp);bad+=1
        elif not p or not os.path.exists(w+'/fw/lab/'+p): print(d,'not at the server',i,lp);bad+=1
        elif h(lp)!=h(w+'/fw/lab/'+p): print(d,'other bytes',i);bad+=1
    print(d,'files',n,'bad',bad)
