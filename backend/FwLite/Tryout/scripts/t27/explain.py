import sqlite3,sys,re,json
# explain.py <db> <log>: why a typed token is not in the project
c=sqlite3.connect(f'file:{sys.argv[1]}?mode=ro',uri=True)
rows=[(t,str(e).lower(),ch) for t,e,ch in c.execute("select c.DateTime,e.EntityId,e.Change from ChangeEntities e join Commits c on c.Id=e.CommitId order by c.DateTime,c.Counter,e.\"Index\"")]
dele={}
for t,e,ch in rows:
    if '"$type":"delete:' in ch: dele[e]=t
par={}
for t,e,ch in rows:
    j=json.loads(ch)
    for k in('EntryId','SenseId'):
        if k in j: par[e]=str(j[k]).lower()
    if '"CreateEntryChange"' in ch: pass
def gone(e):
    while e:
        if e in dele: return dele[e]
        e=par.get(e)
for line in open(sys.argv[2]):
    m=re.search(r'"tok":"(\w+)"',line)
    if line.startswith('seed'): print(line.strip())
    if not m: continue
    tok=m[1]; hits=[r for r in rows if re.search(tok+r'(?!\d)',r[2])]
    if not hits: print('  NEVER STORED',line.strip()); continue
    t,e,ch=hits[-1]; g=gone(e)
    if g: continue
    later=[r for r in rows if r[1]==e and r[0]>t]
    print('  OVERWRITTEN',line.strip(),'\n     ',t[11:23],ch[:200]); [print('      then',r[0][11:23],r[2][:200]) for r in later[:4]]
