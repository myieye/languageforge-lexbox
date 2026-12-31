import re,json,sqlite3,glob
ids=json.load(open('/tmp/run/m32/work/base/ids.json'))
c0=set()
for root,log in (('randomnew','rand-off5'),('randomnew+','rand-on')):
    for l in open(f'/tmp/run/m32/run/{log}.log'):
        seed=l.split()[0]
        for x,n,d in re.findall(r'(\w+) was restored in step (\d+) by (\w+), nobody',l):
            db=f'/tmp/run/m32/work/{root}/{seed}/fresh/shared.sqlite'; c=sqlite3.connect(db)
            r=c.execute("select co.DateTime, co.Metadata, ce.Change from ChangeEntities ce join Commits co on co.Id=ce.CommitId where ce.EntityId=? collate nocase order by 1",(ids[x],)).fetchall()
            mine=[(t[11:19],json.loads(m).get('AuthorId'),json.loads(h)['$type']) for t,m,h in r]
            tail=[q for q in mine if 'delete' in q[2].lower() or 'merge' in q[2].lower() or 'move' in q[2].lower()][-5:]
            steps=[k for k in open(f'/tmp/run/m32/work/{root}/{seed}/log.txt') if re.match(rf'{n} ',k)]
            und=[1 for t,m,h in r if '/DeletedAt' in h and json.loads(m).get('AuthorId')==d]
            print(seed,x,'step',n,d,'wrote an undelete' if und else 'no-op',tail)
