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
            rows.append(json.dumps(d,sort_keys=True,ensure_ascii=False))
        o[n]=sorted(rows)
    o['#integrity']=[str(x) for x in c.execute('pragma integrity_check').fetchall()]; o['#fk']=[str(x) for x in c.execute('pragma foreign_key_check').fetchall()]
    # the latest snapshot of each entity, as the app reads it
    try: o['#latest']=sorted(f"{a} {b}" for a,b in c.execute("select EntityId, count(*)>0 from Snapshots group by EntityId"))
    except Exception as e: o['#latest']=[str(e)]
    return o
a=load(sys.argv[1])
if len(sys.argv)<3: print({k:len(v) for k,v in a.items()}); sys.exit()
b=load(sys.argv[2]); bad=0
for n in sorted(set(a)|set(b)):
    x,y=collections.Counter(a.get(n,[])),collections.Counter(b.get(n,[]))
    g,p=list((x-y).elements()),list((y-x).elements())
    if n not in a: print(f'  only in the second: {n} ({len(b[n])} rows)'); continue
    if n not in b: print(f'  only in the first: {n} ({len(a[n])} rows)'); bad+=1; continue
    if g or p:
        bad+=1; print(f'  {n}: {len(g)} gone, {len(p)} new')
        for s,l in(('-',g),('+',p)):
            for r in l[:int(__import__("os").environ.get("N","2"))]: print('   ',s,r[:700])
print('SAME' if not bad else f'DIFFERENT in {bad}', {k:len(v) for k,v in a.items() if k in('Entry','Sense','Commits','ChangeEntities','CustomView','CommentThread','UserComment','ComplexFormComponents')})
sys.exit(1 if bad else 0)
