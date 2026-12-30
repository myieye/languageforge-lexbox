import sqlite3,sys,json
S,a,b,code=sys.argv[1:5]
A,B=[sqlite3.connect(f'{S}/{x}/projects/{code}.sqlite') for x in(a,b)]
tab=lambda c:{r[0] for r in c.execute("select name from sqlite_master where type='table'")}
for t in sorted(tab(A)&tab(B)):
  if any(k in t for k in('fts','Fts','Snapshots','ProjectData','sqlite','__EF','Search','Lock')):continue
  ca,cb=[[r[1] for r in c.execute(f'pragma table_info("{t}")')] for c in(A,B)];cols=[x for x in ca if x in cb and x!='SnapshotId']
  q=f'select {",".join(chr(34)+x+chr(34) for x in cols)} from "{t}"'
  ra,rb=[set(map(repr,c.execute(q).fetchall())) for c in(A,B)]
  if ra!=rb:print('DIFF',t,len(ra-rb),len(rb-ra),[x[:300] for x in list(ra-rb)[:3]],[x[:300] for x in list(rb-ra)[:3]])
print('only',tab(A)^tab(B))
