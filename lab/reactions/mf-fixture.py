import sqlite3,json,sys
p=sys.argv[1]
c=sqlite3.connect(p)
cols=[r[1] for r in c.execute('pragma table_info("LocalState")')]; key=cols[0]
k,v=c.execute(f'select "{key}","Value" from LocalState where Value like \'%keep-merged%\'').fetchone()
d=json.loads(v); n=json.dumps(d,separators=(',',':'),ensure_ascii=False); print('roundtrip', n==v)
for r in d['Reactions']:
    r['Name']={'keep-merged-entry':'undo-unknown-entry-merges','keep-merged-sense':'undo-unknown-sense-merges'}.get(r['Name'],r['Name'])
d['Reactions'].sort(key=lambda r:r['Name'])
c.execute(f'update LocalState set "Value"=? where "{key}"=?',(json.dumps(d,separators=(',',':'),ensure_ascii=False),k)); c.commit()
c.execute('pragma wal_checkpoint(truncate)'); c.close()
c=sqlite3.connect(p); v=c.execute(f'select "Value" from LocalState where "{key}"=?',(k,)).fetchone()[0]; d=json.loads(v)
ch=d['Versions'][4]['Changes']; e=[x for x in ch if x['ChangeType']=='Merge:Entry'][0]
for n in ('DeleteWithMerged:Entry','DeleteWithMerged:Sense'):
    if not any(x['ChangeType']==n for x in ch): ch.append({**e,'ChangeType':n})
print([x['ChangeType'] for x in ch][:14], ch==sorted(ch,key=lambda x:x['ChangeType']))
ch.sort(key=lambda x:x['ChangeType'])
c.execute(f'update LocalState set "Value"=? where "{key}"=?',(json.dumps(d,separators=(',',':'),ensure_ascii=False),k)); c.commit(); c.execute('pragma wal_checkpoint(truncate)'); c.close()
