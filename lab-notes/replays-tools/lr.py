import sys,re,glob; sys.path.insert(0,'/tmp/run/r2')
import trace as T
c,G=sys.argv[1],sys.argv[2]; x,y=T.pair(c)
for n,o,r in(('A',x,T.before[c]),('B',y,c)):
    own={i for i in o if o[i]['entry']==G}|{G}
    for i,q in o.items():
        if i not in own:
            for k,v in q['p'].items():
                for h in own:
                    if h.encode() in v: print(n,q['c'],i[:8],k[0],'->',o[h]['c'],h[:8],'in other commit' if i in (y if n=='A' else x) else 'NOT in other commit', re.findall(r'guid="([0-9a-f]{8})',v.decode()))
    for f in glob.glob(T.D+r+'/Linguistics/Lexicon/Lexicon_*.lexdb'):
        s=open(f,errors='replace').read(); i=s.find('guid="'+G+'">')
        if i>=0: print(n,re.findall(r'<DateModified\s+val="([^"]*)"',s[i:i+4000])[:1])
