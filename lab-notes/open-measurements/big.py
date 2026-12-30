"""Makes a big made-up project: every word of sena-3 N times, with its whole history (commits, changes, snapshots)."""
import sqlite3,uuid,json,random,re,sys
src,dst,N=sys.argv[1],sys.argv[2],int(sys.argv[3]); random.seed(3)
s=sqlite3.connect(f'file:{src}?mode=ro',uri=True); c=sqlite3.connect(dst); s.backup(c); s.close()
c.execute('pragma foreign_keys=off'); c.execute('pragma journal_mode=wal'); c.execute('pragma synchronous=off')
if N<=1:
    code=sys.argv[4]; c.execute('update ProjectData set Code=?,Name=?,Id=?',(code,code,str(uuid.uuid4()).upper())); c.commit(); sys.exit()
def cols(t): return [r[1] for r in c.execute(f'pragma table_info("{t}")')]
TY=('Entry','Sense','ExampleSentence','ComplexFormComponent')
ents=[r[0] for r in c.execute(f"select distinct EntityId from Snapshots where TypeName in {TY}")]
entset={e.lower() for e in ents}
snaps=[r for r in c.execute(f"select * from Snapshots where TypeName in {TY}")]
ch=[r for r in c.execute("select * from ChangeEntities") if r[cols('ChangeEntities').index('EntityId')].lower() in entset]
comm={r[0]:r for r in c.execute('select * from Commits')}
T={t:[r for r in c.execute(f'select * from "{t}"')] for t in ('Entry','Sense','ExampleSentence','ComplexFormComponents','EntrySearchRecord')}
C={t:cols(t) for t in list(T)+['Snapshots','ChangeEntities','Commits']}
G=re.compile(r'[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}')
CONS=['b','ch','d','f','g','k','l','m','mb','n','nd','ng','ny','p','r','s','t','w','z']; VOW='aeiou'
def pre(n): return CONS[n%len(CONS)]+VOW[(n//3)%5]
import datetime
for n in range(1,N):
    m={}
    def g(x,force=False):
        k=x.lower()
        if k in entset or force or k in m:
            if k not in m: m[k]=str(uuid.UUID(int=random.getrandbits(128),version=4))
            v=m[k]; return v.upper() if x==x.upper() else v
        return x
    def sub(t): return t if t is None else G.sub(lambda z:g(z.group()),t)
    p=pre(n)
    def word(t):
        t=sub(t)
        if t is None: return t
        t=re.sub(r'("(?:LexemeForm|CitationForm)":\{"seh":")',lambda z:z.group(1)+p,t)
        return re.sub(r'("(?:ComplexFormHeadword|ComponentHeadword)":")',lambda z:z.group(1)+p,t)
    used=set()
    ce=C['ChangeEntities']; iC,iE,iCh=ce.index('CommitId'),ce.index('EntityId'),ce.index('Change')
    rows=[]
    for r in ch:
        r=list(r); used.add(r[iC]); r[iC]=g(r[iC],True); r[iE]=g(r[iE]); r[iCh]=word(r[iCh]); rows.append(r)
    sc=C['Snapshots']; ii={k:sc.index(k) for k in('Id','Entity','References','EntityId','CommitId')}
    srows=[]
    for r in snaps:
        r=list(r); used.add(r[ii['CommitId']]); r[ii['Id']]=g(r[ii['Id']],True); r[ii['CommitId']]=g(r[ii['CommitId']],True)
        r[ii['EntityId']]=g(r[ii['EntityId']]); r[ii['Entity']]=word(r[ii['Entity']]); r[ii['References']]=sub(r[ii['References']]); srows.append(r)
    dt=C['Commits'].index('DateTime'); crow=[]
    for u in used:
        r=list(comm[u]); r[0]=g(u,True)
        d=datetime.datetime.fromisoformat(r[dt][:26])+datetime.timedelta(hours=n); r[dt]=d.isoformat(' ')+'1'; crow.append(r)
    def ins(t,rs):
        if rs: c.executemany(f'insert into "{t}"({",".join(chr(34)+k+chr(34) for k in C[t])}) values({",".join("?"*len(C[t]))})',rs)
    ins('Commits',crow); ins('ChangeEntities',rows); ins('Snapshots',srows)
    for t,rs in T.items():
        out=[]
        for r in rs:
            r=list(r)
            for i,(k,v) in enumerate(zip(C[t],r)):
                if t=='EntrySearchRecord':
                    if k=='Id': r[i]=g(v)
                    elif k in('Headword','LexemeForm','CitationForm') and v: r[i]=p+v
                elif isinstance(v,str):
                    if k in('LexemeForm','CitationForm'): r[i]=re.sub(r'("seh":")',lambda z:z.group(1)+p,v)
                    elif k in('ComplexFormHeadword','ComponentHeadword') and v: r[i]=p+v
                    elif k=='SnapshotId': r[i]=g(v)
                    else: r[i]=sub(v)
            out.append(r)
        ins(t,out)
    c.commit(); print(n,len(crow),flush=True)
code=sys.argv[4]; c.execute('update ProjectData set Code=?,Name=?,Id=?',(code,code,str(uuid.uuid4()).upper())); c.commit()
c.execute('pragma foreign_keys=on'); print('fk',c.execute('pragma foreign_key_check').fetchmany(3))
for t in list(T)+['Commits','ChangeEntities','Snapshots']: print(t,c.execute(f'select count(*) from "{t}"').fetchone())
c.execute('pragma wal_checkpoint(truncate)')
