import json,sys,collections
r=json.load(open(sys.argv[1])); want=set(sys.argv[2].split(','))
c=collections.Counter()
for f,d in sorted(r['files'].items()):
    src=d['source'].split('\n')
    ms=[m for m in d['mutants'] if m['status']!='Ignored']
    if not ms: continue
    for m in ms: c[m['status']]+=1
    ss=[m for m in ms if m['status'] in want]
    if not ss: continue
    print('##',f.split('/')[-1], dict(collections.Counter(m['status'] for m in ms)))
    for m in sorted(ss,key=lambda m:m['location']['start']['line']):
        l=m['location']; s=l['start'];e=l['end']
        o=src[s['line']-1][s['column']-1:(e['column']-1 if e['line']==s['line'] else None)]
        print(m['id'],m['status'][0],s['line'],m['mutatorName'][:14],'|',o.strip()[:110],'=>',m['replacement'].replace('\n',' ')[:90])
print(c)
