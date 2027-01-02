import json,sqlite3
tr=json.load(open('trace.json'))
for d in 'AB':
    c=sqlite3.connect(f'file:worlds/ui/{d}/lab.sqlite?mode=ro',uri=True)
    ch='\n'.join(r[0] for r in c.execute("select e.Change from Commits c join ChangeEntities e on e.CommitId=c.Id where c.DateTime>'2026-12-30 04:50'"))
    l=tr[d]; clicks=[(i,e) for i,e in enumerate(l) if e[1]=='click']
    print(d,len(clicks),'typed',sum(e[1]=='KILLED' for e in l),'kills')
    for k,(i,e) in enumerate(clicks):
        v=e[4]
        if '"'+v+'"' in ch or '"Text":"'+v in ch: continue
        nxt=next((x for _,x in clicks[k+1:] if x[2:4]==e[2:4]),None)
        print('MISSING',e,'next same field',nxt and nxt[0]-e[0]); print('     ',[' '.join(map(str,q))[:60] for q in l[max(0,i-3):i+7]])
