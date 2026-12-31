"""is each link that the last sync with FieldWorks deleted one that closes a loop with the others?"""
from names import *
for d in sys.argv[1:]:
    s = {i: (t, e.get('Obj', e)) for i, (t, e) in snapshots(d).items()}; n = names(d); c = sqlite3.connect(db(d))
    gone = [json.loads(x)['EntityId'] for x, m in c.execute("select ce.Change, c.Metadata from ChangeEntities ce join Commits c on c.Id = ce.CommitId order by c.DateTime") if ('delete:ComplexFormComponent' in x or 'delete:Variant"' in x) and 'FieldWorks' in m]
    def ends(e): return (e.get('ComplexFormEntryId') or e.get('VariantEntryId')), (e.get('ComponentEntryId') or e.get('MainEntryId'))
    alive = {i: ends(e) for i, (t, e) in s.items() if t in ('ComplexFormComponent', 'Variant') and not e.get('DeletedAt')}
    for g in gone:
        a, b = ends(s[g][1]); seen = {b}; path = {b: [b]}; todo = [b]
        links = {**alive, **{h: ends(s[h][1]) for h in gone if h != g}}
        while todo:
            x = todo.pop()
            for p, q in links.values():
                if p == x and q not in seen: seen.add(q); path[q] = path[x] + [q]; todo.append(q)
        print(d.split('/')[-2], n[a], '->', n[b], 'sense', n.get(s[g][1].get('ComponentSenseId') or s[g][1].get('MainSenseId')), '| loop:' if a in path else '| NO LOOP', ' -> '.join(n[p] for p in path.get(a, [])))
