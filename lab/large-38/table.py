import json,sys
tag=sys.argv[1]; d={}
for b in ('before','after'):
    for l in open(f'/tmp/run/large38/{tag}-{b}.jsonl'):
        try: j=json.loads(l)
        except: 
            print(b,l[:200]); continue
        if 'op' in j: d.setdefault(j['op'],{}).setdefault(b,[]).append((j.get('min',j.get('ms',j.get('mb'))),j.get('ms',0) ,j.get('cpuMin',0), j.get('error','')[:60]))
for op,v in d.items():
    f=lambda x: f"min {min(a[0] for a in x if a[0] is not None):.1f} med {sorted(a[1] for a in x)[len(x)//2]:.1f} {x[0][3]}" if x and any(a[0] is not None for a in x) else str(x)
    print(f"{op:62} | {f(v.get('before')):34} | {f(v.get('after'))}")
