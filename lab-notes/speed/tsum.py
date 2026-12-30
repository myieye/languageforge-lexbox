import sys,re
op=None;d={}
for l in open(sys.argv[1]):
    if l.startswith('#####'): op=l[6:].strip(); d[op]=[]; continue
    m=re.match(r'\[ *([\d.]+) ms\] (.*)',l)
    if m and op: d[op].append((float(m[1]),m[2]))
for op,s in d.items():
    if len(sys.argv)>2 and sys.argv[2] not in op: continue
    print(f'## {op}: {len(s)} statements, {sum(x for x,_ in s):.0f} ms')
    for t,q in s:
        if t>=float(sys.argv[3] if len(sys.argv)>3 else 2): print(f'   {t:6.1f}  {re.sub('[ ⏎]+',' ',q)[:int(sys.argv[4]) if len(sys.argv)>4 else 260]}')
