import json,sys,glob
rep={}
for r in('sync1','sync2'):
    d=json.load(open(f'out-{r}/reports/mutation-report.json'))
    for f,x in d['files'].items():
        src=x['source'].split('\n')
        for m in x['mutants']:
            l,e=m['location']['start'],m['location']['end']
            rep[r,m['id']]=(f.split('/')[-1][:-3],l['line'],src[l['line']-1].strip()[:130],m['mutatorName'][:12],m['replacement'].replace('\n',' ')[:80])
for f in sys.argv[1:]:
    r='sync1' if ('CustomFieldsSync' in f or 'CrdtFw' in f) else 'sync2'
    for i,x in json.load(open(f)).items():
        if x['r']!='killed': print(i,x['r'],*rep[r,i],sep=' | ')
