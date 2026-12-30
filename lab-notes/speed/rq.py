import sqlite3,sys,time,re
sql=[l for l in open('trace-rev.txt') if 'WITH RECURSIVE Word' in l][-1]; sql=re.sub(r'^\[ *[\d.]+ ms\] ','',sql)
sql=sql.replace('⏎','\n')
sql=sql[sql.index('WITH RECURSIVE'):sql.rindex(') AS "s"')]
open('rev.sql','w').write(sql)
c=sqlite3.connect('file:dbg3/crdt.sqlite?mode=ro',uri=True); c.execute('pragma cache_size=-2000')
def t(q):
    s=time.time(); r=c.execute(q).fetchall(); return round((time.time()-s)*1000),len(r)
print('all',t(sql))
i=sql.index('SELECT json_group_array'); head=sql[:i]
for n in ['Word','Deleted','SenseOf','Merge','MergedIn','Link','Part','LinkFromOther','Moved','ParentOfMoved','LinkEnd','Touch','SeenBefore','Unseen']:
    print(n,t(head+f'SELECT * FROM {n}'))
for r in c.execute('explain query plan '+sql): print(r[0],r[1],r[3])
