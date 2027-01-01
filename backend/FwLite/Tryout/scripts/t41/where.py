# where.py <sqlite> <token>...: which change wrote a text, what came after it on the same object, and whether that or its owners are deleted
import sqlite3,sys,json,re
c=sqlite3.connect(f'file:{sys.argv[1]}?mode=ro',uri=True)
for t in sys.argv[2:]:
    print('##',t)
    for cid,eid,ch,dt in c.execute("select e.CommitId,e.EntityId,e.Change,c.DateTime from ChangeEntities e join Commits c on c.Id=e.CommitId where e.Change like ? order by c.DateTime",(f'%{t}%',)).fetchall()[:3]:
        print('  wrote',dt[11:23],eid[:8],re.sub(r'\s+',' ',ch)[:230])
        ids=[eid]; 
        s=c.execute("select EntryId from Sense where Id=?",(eid,)).fetchone(); x=c.execute("select SenseId from ExampleSentence where Id=?",(eid,)).fetchone()
        own=json.loads(ch); ids+=[str(own.get(k)).upper() for k in('EntryId','SenseId') if own.get(k)]; ids+=[y[0] for y in(s,x) if y]
        for sid in list(ids):
            r=c.execute("select json_extract(Entity,'$.EntryId') from Snapshots where EntityId=? limit 1",(sid,)).fetchone()
            if r and r[0]: ids.append(r[0].upper())
        for i in dict.fromkeys(ids):
            for ch2,d2 in c.execute("select e.Change,c.DateTime from ChangeEntities e join Commits c on c.Id=e.CommitId where e.EntityId=? and c.DateTime>? order by c.DateTime",(i,dt)).fetchall()[:6]: print('    later',d2[11:23],i[:8],re.sub(r'\s+',' ',ch2)[:190])
