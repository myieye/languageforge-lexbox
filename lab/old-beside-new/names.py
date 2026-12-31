from obnlib import *
def names(dev):
    s = snapshots(dev); n = {}
    for i, (t, e) in s.items():
        e = e.get('Obj', e)
        n[i] = {'Entry': lambda: e['LexemeForm'].get('seh'), 'Sense': lambda: e['Gloss'].get('en')}.get(t, lambda: None)() or f'{t}:{i[:8]}'
        if e.get('DeletedAt'): n[i] += '(deleted)'
    return n
def commits(dev, last):
    """the newest commits, readable"""
    c = sqlite3.connect(db(dev)); n = names(dev); out = []
    for i, dt, m in c.execute('select Id, DateTime, Metadata from Commits order by DateTime desc, Counter desc, Id desc limit ?', (last,)).fetchall():
        for x, in c.execute('select Change from ChangeEntities where CommitId=? order by "Index"', (i,)):
            for k, v in n.items(): x = x.replace(k, v)
            out.append(f'{dt[11:23]} {json.loads(m).get("AuthorName")} {x[:300]}')
    return out
if __name__ == '__main__': print('\n'.join(commits(sys.argv[1], int(sys.argv[2]))))
