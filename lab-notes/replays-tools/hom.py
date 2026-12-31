# hom.py <commit> [guid..]: number, headword (hash) in the numbering writing system, and the homographs of the words of a finding
import sys,re,hashlib,glob; sys.path.insert(0,'/tmp/run/r2')
import trace as T, parse
c=sys.argv[1]; x,y=T.pair(c)
gs=sys.argv[2:] or [g for l in parse.res[c][2] if 'Homogr' in l or 'DateMod' in l for g in re.findall(r'[0-9a-f]{8}-[0-9a-f-]{27}',l)[:1]]
def ws(rev):
    s=''.join(open(f,errors='replace').read() for f in glob.glob(T.D+rev+'/General/*.langproj'))
    m=re.search(r'<HomographWs>\s*<Uni>([^<]*)',s); return m[1] if m else re.search(r'<CurVernWss>\s*<Uni>(\S*)',s)[1].split('<')[0]
strip=lambda v: re.sub(rb'<[^>]*>',b'',v).strip()
def head(o,e,w):
    r=o[e]; cf=strip(r['p'].get(('CitationForm',w),b''))
    for l in r['order'].get('LexemeForm',[]):
        f=strip(o[l]['p'].get(('Form',w),b'')); m=T.show(o[l]['p'].get(('MorphType',''),b''),o)[8:16]; return (cf or f),m
    return cf,'?'
for n,o,rev in (('A',x,T.before[c]),('B',y,c)):
    w=ws(rev); H={}
    for e in o:
        if o[e]['c']=='LexEntry': H.setdefault(head(o,e,w)[0],[]).append(e)
    for g in dict.fromkeys(gs):
        g=next((k for k in o if k.startswith(g)),g)
        if g not in o: print(n,g[:8],'absent'); continue
        h,m=head(o,g,w); print(n,g[:8],'num',o[g]['p'].get(('HomographNumber',''),b'')[-5:-2],'headword',hashlib.md5(h).hexdigest()[:5] if h else 'NONE',m, 'homographs' if h else '', [(e[:8],o[e]['p'].get(('HomographNumber',''),b'')[-5:-2],head(o,e,w)[1]) for e in (H[h] if h else [])])
