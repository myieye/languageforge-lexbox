import sys,re
rows=open(sys.argv[1]).read().split('\n## ')
flt=sys.argv[2] if len(sys.argv)>2 else ''
modes=(sys.argv[3] if len(sys.argv)>3 else '0,1').split(',')
n=0
for r in rows:
    r=r.lstrip('# ')
    head,_,rest=r.partition('\n')
    m=re.split(r'^(\d) ',rest,flags=re.M)
    d={m[i]:m[i+1].strip() for i in range(1,len(m)-1,2)}
    a,b=(re.sub(r'\?','?',d.get(x,'')) for x in modes[:2])
    if flt=='bad':
        if any(k in v for v in d.values() for k in('FAILED','CRDT','NEXT')): print(head,d);n+=1
    elif a!=b: print(head+'\n  '+modes[0]+' '+a+'\n  '+modes[1]+' '+b);n+=1
print(n,'of',len(rows))
