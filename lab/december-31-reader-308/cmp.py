import sys,glob
# cmp.py suffix : compares old/author/new
suf=sys.argv[1]; show=int(sys.argv[2]) if len(sys.argv)>2 else 6
d={}
for m in ('old','author','new'):
    try: rows=[l.rstrip('\n').split('\t') for l in open(f'/tmp/run/r308/{m}-{suf}.tsv')]
    except FileNotFoundError: continue
    d[m]={r[0]:r for r in rows if r[0]!='#'}; 
    print(m,'faults',sum(1 for r in d[m].values() if r[5]),'of',len(d[m]),rows[-1][1])
for a,b in (('old','author'),('old','new'),('author','new')):
    if a in d and b in d:
        w=[k for k in d[b] if d[b][k][5] and not d[a][k][5]]; g=[k for k in d[b] if d[a][k][5] and not d[b][k][5]]
        print(f'{b} vs {a}: better {len(g)}, worse {len(w)}')
        for k in w[:show]: print('  ',k,d[b][k][1:], '| before:',d[a][k][4])
