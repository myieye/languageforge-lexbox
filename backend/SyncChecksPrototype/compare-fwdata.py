import sys,re,collections,xml.etree.ElementTree as ET
def load(p):
    d={}
    for _,e in ET.iterparse(p):
        if e.tag=='rt':
            props={'@owner':e.get('ownerguid')}
            for c in e: props[c.tag if c.tag!='Custom' else 'Custom:'+c.get('name','')]=re.sub(rb'\s+',b' ',ET.tostring(c)).strip()
            d[e.get('guid')]=(e.get('class'),props); e.clear()
    return d
base,target,got=map(load,sys.argv[1:4])
c=collections.Counter()
for g in base.keys()|target.keys()|got.keys():
    B,T,G=(x.get(g) for x in(base,target,got)); cls=(B or T or G)[0]
    if None in(B,T,G) and not(B==T==G):
        st=lambda x:'-' if x is None else 'x'
        c[(f'OBJECT base{st(B)} target{st(T)} got{st(G)}',cls,'')]+=1
        if T is None or G is None: continue
        if B is None: B=(cls,{})
    for p in B[1].keys()|T[1].keys()|G[1].keys():
        b,t,o=(x[1].get(p) for x in(B,T,G))
        if b==t==o: continue
        k='applied' if o==t else 'not applied (unmodelled, untouched)' if o==b else 'UNEXPECTED: neither'
        if b==t: k='UNEXPECTED: touched something history did not'
        c[(k,cls,p)]+=1
print(len(base),len(target),len(got),'objects')
for k,n in sorted(c.items()): print(n,*k,sep='\t')
