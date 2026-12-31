import json,sys,collections
def load(tag):
    r={};heads=[]
    for i in range(1,6):
        try: f=open(f'/tmp/cases-{tag}-{i}.jsonl')
        except FileNotFoundError: continue
        for l in f:
            d=json.loads(l)
            if d.get('head'): heads.append(d); continue
            r[(d['F'],d['L'],d['shape'])]=d
    return r,heads
import re
def norm(t): return tuple(sorted(x for x in re.split(r'; | ',t) if x))
def texts(side):
    """everything written, per entry"""
    out={}
    for n,e in (side or {}).items():
        for k in('note','lit','cit'): out[n,k]=norm(e[k])
        for s in e['senses']:
            out[n,s['s'],'gloss']=norm(s['gloss']); out[n,s['s'],'def']=norm(s['def']); out[n,s['s'],'ex']=tuple(sorted(s['ex'])); out[n,s['s'],'dom']=tuple(s['dom'])
    return out
def dif(a,b):
    A,B=texts(a),texts(b); return {k:(A.get(k),B.get(k)) for k in sorted(A.keys()|B.keys(),key=str) if A.get(k)!=B.get(k)}
new,hn=load(sys.argv[1] if len(sys.argv)>1 else 'new'); plain,hp=load(sys.argv[2] if len(sys.argv)>2 else 'plain')
base,_=load('new')
for k,d in new.items():
    if d['control'] is None and k in base: d['control']=base[k]['control']
for a,b in zip(hn,hp): print({k:v for k,v in a.items() if k!='errors'},'errors',len(a['errors']),'| plain',b['first'],b['second'],b['third'],round(b['syncTime'],1))
errs=collections.Counter((e['F'],e['L'],e['side'],e['Message'][:90]) for h in hn for e in h['errors']); print(*errs.items(),sep='\n')
print('cases',len(new),'not equal sides now:',sum(d['crdt']!=d['fw'] for d in new.values()),'plain:',sum(d['crdt']!=d['fw'] for d in plain.values()),'changed by 2nd sync now',sum(d['crdt']!=d['crdt2'] or d['fw']!=d['fw2'] for d in new.values()),'plain',sum(d['crdt']!=d['crdt2'] or d['fw']!=d['fw2'] for d in plain.values()))
print('## non-merges: differ from plain')
c=collections.Counter(); ex={}
for k,d in new.items():
    if k[0][0]!='N' or k not in plain: continue
    x=dif(plain[k]['crdt'],d['crdt'])
    c[k[0],'n']+=1
    if x: c[k[0],'diff']+=1; ex.setdefault(k[0],[]).append((k[1],k[2],x))
for f in sorted({k[0] for k in new if k[0][0]=='N'},key=lambda s:int(s[1:])): print(f,c[f,'diff'],'/',c[f,'n'],'Ls',sorted({e[0] for e in ex.get(f,[])}))
json.dump({k:[(a,b,{str(z):y for z,y in x.items()}) for a,b,x in v] for k,v in ex.items()},open('/tmp/cases-examples.json','w'),indent=0)
print('## merges vs control (liblcm)')
tot=collections.Counter(); bad=collections.defaultdict(list)
for k,d in new.items():
    if k[0][0]!='M': continue
    ctl=d['control']; n=dif(ctl,d['crdt']); p=dif(ctl,plain[k]['crdt']) if k in plain else {}
    tot[k[0],'n']+=1; tot[k[0],'newbad']+=bool(n); tot[k[0],'plainbad']+=bool(p); tot[k[0],'better']+=bool(p) and not n; tot[k[0],'worse']+=bool(n) and not p
    dup=[z for z,v in texts(d['crdt']).items() if len(set(v))!=len(v)]; pdup=[z for z,v in texts(plain[k]['crdt']).items() if len(set(v))!=len(v)] if k in plain else []
    cd=[z for z,v in texts(ctl).items() if len(set(v))!=len(v)]
    tot[k[0],'dup']+=bool(set(dup)-set(cd)); tot[k[0],'pdup']+=bool(set(pdup)-set(cd))
    if n: bad[k[0],k[1]].append((k[2],n,'plain ok' if not p else 'plain also'))
for f in sorted({k[0] for k in new if k[0][0]=='M'},key=lambda s:int(s[1:])): print(f,{z:tot[f,z] for z in('n','plainbad','newbad','better','worse','pdup','dup')})
if '-v' in sys.argv:
    for k,v in bad.items():
        for s,n,p in v: print(k,s,p,{('.'.join(z)):y for z,y in n.items()})
if '-w' in sys.argv:
    print('## worse than plain')
    for k,d in new.items():
        if k[0][0]=='M' and k in plain:
            n=dif(d['control'],d['crdt']); p=dif(d['control'],plain[k]['crdt'])
            for z,y in n.items():
                if z not in p or p[z]!=y:
                    if not(z in p) : print(k,z,'control',y[0],'now',y[1])
if '-d' in sys.argv:
    print('## doubled words')
    for k,d in new.items():
        for w,dd in (('now',d),('plain',plain.get(k))):
            if not dd: continue
            for z,v in texts(dd['crdt']).items():
                if z[-1] in('ex','dom'): continue
                if len(set(v))!=len(v):
                    c=texts(d['control']).get(z) if d['control'] else None
                    if c is None or len(set(c))==len(c): print(w,k,z,v,'control',c)
if '-l' in sys.argv:
    words={'t':['typed'],'x':['more'],'b':['typed','mine'],'o':['mine'],'n':['ga3','new'],'e':['e4:e4'],'E':['typed'],'k':['2']}
    def lost(d,L):
        blob=json.dumps(d['crdt']); return [w for w in words.get(L,[]) if w not in blob]
    # count per place: how many times each new word is in the control but missing
    def missing(d):
        A,B=collections.Counter(),collections.Counter()
        for src,c in((d['control'],A),(d['crdt'],B)):
            for z,v in texts(src).items(): c.update(v)
        return A-B
    c=collections.Counter()
    for k,d in new.items():
        if k[0][0]!='M' : continue
        for tag,dd in(('new',d),('plain',plain.get(k))):
            if not dd: continue
            dd=dict(dd,control=d['control']); m={w:n for w,n in missing(dd).items() if w in('typed','mine','more','new','ga3','e4:e4','2','e3:e3')}
            c[tag,k[1],'cases']+=1; c[tag,k[1],'lost']+=bool(m)
    for L in 'z t c x b s o n e m v d D E k u g h'.split(): print(L,'plain',c['plain',L,'lost'],'now',c['new',L,'lost'],'of',c['new',L,'cases'])
    print('total plain',sum(v for k,v in c.items() if k[0]=='plain' and k[2]=='lost'),'now',sum(v for k,v in c.items() if k[0]=='new' and k[2]=='lost'))
