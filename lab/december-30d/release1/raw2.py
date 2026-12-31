"""raw.py <a.sqlite> [<b.sqlite>]: every row of every table, without what a rebuild may change (ids of snapshots, the bookkeeping, the search index's own tables). With two files: what differs."""
import sqlite3,sys,json,collections
SKIP={'__EFMigrationsHistory','__EFMigrationsLock','sqlite_sequence','Snapshots','Checkpoints','sqlite_stat1'}
def load(f):
    c=sqlite3.connect('file:'+f+'?mode=ro',uri=True); o={}
    for (n,) in c.execute("select name from sqlite_master where type='table' and name not like 'EntrySearchRecord_%'").fetchall():
        if n in SKIP: continue
        try: q=c.execute(f'select * from "{n}"')
        except Exception as e: o[n]=['ERR '+str(e)]; continue
        k=[d[0] for d in q.description]; rows=[]
        for r in q:
            d=dict(zip(k,r)); d={a:(b.decode('utf8','replace') if isinstance(b,bytes) else b) for a,b in d.items() if a not in('SnapshotId','Hash','ParentHash','IsSnapshotCheckpoint')}
            for a,b in list(d.items()):
                if isinstance(b,str) and b[:1] in '{[':
                    try: d[a]=json.loads(b)
                    except: pass
            if n=='LocalState' and d.get('Key')=='harmony:modelVersions': continue
            if n=='Commits': d['DateTime']=d['DateTime'][:26].rstrip('0'); (d.get('Metadata') or {}).pop('ExtraMetadata',None)
            if __import__('os').environ.get('LOOSE'):
                for a in ('CustomFields','ParentSenseId','ComplexFormHeadword','ComponentHeadword','HomographNumber'): d.pop(a,None)
                for a in ('SemanticDomains','ComplexFormTypes','PublishIn'):
                    if isinstance(d.get(a),list): d[a]=sorted(x['Id'] for x in d[a])
            rows.append(json.dumps(d,sort_keys=True,ensure_ascii=False))
        o[n]=sorted(rows)
    o['#integrity']=[str(x) for x in c.execute('pragma integrity_check').fetchall()]; o['#fk']=[str(x) for x in c.execute('pragma foreign_key_check').fetchall()]
    # the latest snapshot of each entity, as the app reads it
    try: o['#latest']=sorted(f"{a} {b}" for a,b in c.execute("select EntityId, count(*)>0 from Snapshots group by EntityId"))
    except Exception as e: o['#latest']=[str(e)]
    return o

SKIPT={'ProjectData','LocalState','LocalResource','UnreadComments','EntrySearchRecord','#latest','sqlite_stat1'}
a,b=load(sys.argv[1]),load(sys.argv[2]); out=[]
for n in sorted((set(a)|set(b))-SKIPT):
    if n.startswith('#'):
        for x,l in((a,1),(b,2)):
            if x[n] not in ([],["('ok',)"]): out.append(f'{n} in {l}: {x[n][:3]}')
        continue
    x,y=collections.Counter(a.get(n,[])),collections.Counter(b.get(n,[])); g,p=list((x-y).elements()),list((y-x).elements())
    if g or p: out.append(f'{n}: {len(g)} only first, {len(p)} only second'); out+=['    - '+r[:500] for r in g[:2]]+['    + '+r[:500] for r in p[:2]]
print(sys.argv[3],'equal' if not out else 'DIFFERENT'); [print('  ',o) for o in out[:14]]
