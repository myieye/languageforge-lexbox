# font.py <commit>: what differs in each writing system file: fonts, collation, other parts by path (no texts other than font names)
import sys,re,glob,os; sys.path.insert(0,'/tmp/run/r3')
import trace as T, xml.etree.ElementTree as ET
c=sys.argv[1]; b=T.before[c]; A,B=T.arch(b)+'/WritingSystemStore/',T.arch(c)+'/WritingSystemStore/'
def parts(f):
    r={}
    if not os.path.exists(f): return None
    def w(e,p):
        t=re.sub(r'\{[^}]*\}','',e.tag); p=p+'/'+t; at=sorted(e.attrib.items())
        if t!='generation' : r.setdefault(p,[]).append((str(at),(e.text or '').strip()))
        for x in e: w(x,p)
    w(ET.parse(f).getroot(),''); return {k:sorted(v) for k,v in r.items()}
for n in sorted({os.path.basename(f) for d in(A,B) for f in glob.glob(d+'*.ldml')}):
    x,y=parts(A+n),parts(B+n)
    if x is None or y is None: print(n,'only in','B' if x is None else 'A'); continue
    d=[k for k in sorted(set(x)|set(y)) if x.get(k)!=y.get(k) and any((a[1] or a[0]!='[]') for a in (x.get(k) or [])+(y.get(k) or []))]
    if d: print(n,[k[5:] for k in d if '/localeDisplayNames' not in k and '/dates' not in k and '/numbers' not in k][:9]); 
    for k in d:
        if k.endswith('/font') or k.endswith('defaultFontFamily'): print('    ',[a[0] for a in x.get(k,[])],'->',[a[0] for a in y.get(k,[])])
