import json,sys
m={}
for f in('hand/merge.map','hand/msync.map'): m.update(json.load(open(f)))
for f in sys.argv[1:]:
    for i,r in sorted(json.load(open(f)).items()):
        if r['r']!='killed':
            v=m[i]; k=[x for x in sorted(m) if m[x][:2]==v[:2]].index(i)+1
            print(i,r['r'],f'#{k}',v[0][:-3],'|',v[2])
