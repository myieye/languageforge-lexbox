import sqlite3,sys,time
for f in sys.argv[2:]:
    c=sqlite3.connect(f'file:{f}?mode=ro',uri=True); print('==',f, sqlite3.sqlite_version, 'stat1:', c.execute("select count(*) from sqlite_master where name='sqlite_stat1'").fetchone()[0])
    try: print(c.execute("select tbl,idx,stat from sqlite_stat1 where tbl in ('Sense','Snapshots','Entry')").fetchall())
    except Exception as e: print(e)
    print([r[0] for r in c.execute("select name from sqlite_master where type='index' and tbl_name in ('Sense','Snapshots','ChangeEntities','Commits','ComplexFormComponents','Entry')")])
    pos=c.execute('select PartOfSpeechId from Sense where PartOfSpeechId is not null limit 1').fetchone()[0]
    q=f"select count(*) from Entry e where exists(select * from Sense s where e.Id=s.EntryId and s.PartOfSpeechId='{pos}')"
    for r in c.execute('explain query plan '+q): print('  ',r[3])
