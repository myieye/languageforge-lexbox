import json,sys
S='/tmp/claude-0/-home-user/57d8fce8-206e-555a-9d32-b1e97576f2f5/scratchpad/mut/'
rep,res=sys.argv[1:3]
r=json.load(open(S+rep+'/reports/mutation-report.json')); d=json.load(open(S+res))
for f,x in sorted(r['files'].items()):
    src=x['source'].split('\n')
    for m in x['mutants']:
        if d.get(m['id'],{}).get('r') in('survived','timeout'):
            l=m['location']['start'];e=m['location']['end']
            o=src[l['line']-1][l['column']-1:(e['column']-1 if e['line']==l['line'] else None)]
            print(m['id'],f.split('/')[-1][:-3],l['line'],o.strip()[:90],'=>',m['replacement'].replace('\n',' ')[:60])
