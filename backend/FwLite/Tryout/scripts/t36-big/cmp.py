import sqlite3,sys
A,B=[sqlite3.connect(f'file:{x}/projects/lab.sqlite?mode=ro',uri=True) for x in sys.argv[1:3]]
tab=lambda c:{r[0] for r in c.execute("select name from sqlite_master where type='table'")}
n=0
for t in sorted(tab(A)&tab(B)):
  if any(k in t for k in('EntrySearchRecord','fts','Fts','Snapshots','ProjectData','sqlite','__EF','Lock','LocalResource','ClientId')) and t!='Snapshots_':continue
  ca,cb=[[r[1] for r in c.execute(f'pragma table_info("{t}")')] for c in(A,B)];cols=['Id'] if t=='Commits' else ['CommitId','Index','EntityId'] if t=='ChangeEntities' else [x for x in ca if x in cb and x not in('SnapshotId','SyncDate','IsSnapshotCheckpoint')]
  q=f'select {",".join(chr(34)+x+chr(34) for x in cols)} from "{t}"'
  try: ra,rb=[set(map(repr,c.execute(q))) for c in(A,B)]
  except Exception as e: print('skip',t,e); continue
  n+=1
  if ra!=rb:print('DIFF',t,len(ra-rb),len(rb-ra),[x[:130] for x in sorted(ra-rb)[:2]],[x[:130] for x in sorted(rb-ra)[:2]])
print(n,'tables compared; only in one:',tab(A)^tab(B))
# search index against the words
for name,c in zip(sys.argv[1:3],(A,B)):
  for t in tab(c):
    if 'Search' in t and not any(t.endswith(s) for s in('_data','_idx','_content','_docsize','_config')):
      try: print(name[-1],t,c.execute(f'select count(*) from "{t}"').fetchone(), 'words',c.execute('select count(*) from Entry').fetchone())
      except Exception as e: print(name,t,e)
