# explain.py <sqlite> <check name> <log>: why each missing text is gone, from the commits
import sqlite3,sys,json,re,collections
c=sqlite3.connect(f'file:{sys.argv[1]}?mode=ro',uri=True); log=open(sys.argv[3]).read(); blk=log.split(f'CHECK {sys.argv[2]}\n')[1].split('texts typed')[0]
miss=[json.loads(re.match(r"  MISSING (\{.*?\}) WHY",l)[1]) for l in blk.split('\n') if l.startswith('  MISSING')]
ch=[(d,i.upper(),json.loads(x),x) for d,i,x in c.execute("select c.DateTime,e.EntityId,e.Change from ChangeEntities e join Commits c on c.Id=e.CommitId where c.DateTime>'2027-01-01 04:36' order by c.DateTime,c.Counter,e.'Index'")]
by=collections.defaultdict(list)
for x in ch: by[x[1]].append(x)
parent={}
for i,p in c.execute("select Id,EntryId from Sense"): parent[i.upper()]=p.upper()
for i,p in c.execute("select Id,SenseId from ExampleSentence"): parent[i.upper()]=p.upper()
for i,en in c.execute("select EntityId,Entity from Snapshots where TypeName in ('Sense','ExampleSentence','UserComment','CommentThread')"):
    o=json.loads(en); o=o.get('Obj',o); p=next((o[k] for k in('EntryId','SenseId','CommentThreadId','SubjectId') if o.get(k)),None)
    if p and i.upper() not in parent: parent[i.upper()]=str(p).upper()
count=collections.Counter()
for m in miss:
    w=next((x for x in ch if m['t'] in x[3]),None)
    if not w: why='never stored'+(' ('+m['closed']+')' if m.get('closed') else ' !!!')
    else:
        d,i,o,s=w; chain=[i]
        while chain[-1] in parent and parent[chain[-1]] not in chain: chain.append(parent[chain[-1]])
        why=None
        for k in chain:
            last=[x for x in by[k] if x[2]['$type'].startswith(('delete:','Merge:','DeleteWithMerged','UndoMerge:')) or '/DeletedAt' in x[3]]
            if last and last[-1][0]>=d and last[-1][2]['$type'].startswith(('delete:','DeleteWithMerged')): why='deleted '+('itself' if k==i else 'with its owner'); break
        if not why:
            paths=[p['path'] for p in (o.get('PatchDocument') or o.get('Patch') or []) if m['t'] in json.dumps(p,ensure_ascii=False)] or ([f"{o.get('FieldId')}{o.get('Ws')}"] if 'FieldId' in o else [])
            later=[x for x in by[i] if x[0]>d and (any(p['path'] in paths for p in (x[2].get('PatchDocument') or x[2].get('Patch') or [])) or f"{x[2].get('FieldId')}{x[2].get('Ws')}" in paths)]
            if 'Create' in o['$type']: later=[x for x in by[i] if x[0]>d and 'PatchDocument' in x[3]]
            mer=[x for x in ch if x[0]>d and x[2]['$type'].startswith(('Merge','UndoMerge')) and any(k.lower() in x[3].lower() for k in chain)]
            why='typed over later by '+('FieldWorks' if 'qf' in later[0][3] else 'somebody') if later else 'a merge of its word' if mer else '??? '+s[:200]
    count[re.sub(r'\(.*','',why)[:40]]+=1
    if '?' in why or '!' in why or len(sys.argv)>4: print(m['t'],m['fid'],m['how'],why)
print(dict(count))
