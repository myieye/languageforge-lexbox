# checks for each finding whether the raw data show the cause; prints "??" when a cause isn't shown by the data
import sys,re
sys.path.insert(0,'/tmp/run/r2')
import trace as T, parse, content
G=r'[0-9a-f]{8}-[0-9a-f-]{27}'
def ch(o,g,prop=None): return [i for k,v in o[g]['order'].items() if prop in(None,k) for i in v] if g in o else []
def P(o,g): return o[g]['p'] if g in o else {}
def refs(o,g,prop): return re.findall(G,b''.join(v for k,v in P(o,g).items() if k[0]==prop).decode())
def variant(o,g): return any(k[0]=='VariantEntryTypes' for k in P(o,g)) or b"'0'" in P(o,g).get(('RefType',''),b'')
def refstate(o,g): return dict(kind='variant' if variant(o,g) else 'complex',types=len(refs(o,g,'ComplexEntryTypes')+refs(o,g,'VariantEntryTypes')),comps=len(refs(o,g,'ComponentLexemes')),compexist=[t in o for t in refs(o,g,'ComponentLexemes')],other=sorted({k[0] for k in P(o,g)}-{'HideMinorEntry','RefType','ComplexEntryTypes','VariantEntryTypes','ComponentLexemes'}))
def pos(o,g): return [r[:8] for r in refs(o,g,'PartOfSpeech')]
def why(c):
    x,y=T.pair(c); s,f,d,_=parse.res[c]
    print('==',c,s,f[:700])
    for l in d:
        m=re.match(r'\s*(\w+): (.+?), (\S.*?) of (\S*?): (.*)$',l)
        if not m:
            if ':' in l and not l.strip().startswith('replay/'): print('  raw',l[:250])
            continue
        k,sub,g,ow,v=m.groups(); r=None
        inA,inB=g in x,g in y
        if sub.startswith('LexEntryRef') and '(deleted)' in sub: r=('A',refstate(x,g),'entry in B',x.get(g,{}).get('owner') in y, 'B refs',[refstate(y,i) for i in ch(y,ow,'EntryRefs')],'A refs',len(ch(x,ow,'EntryRefs')))
        elif sub.startswith('LexEntryRef') and '(created)' in sub: r=('B',refstate(y,g),'other refs in B',[refstate(y,i) for i in ch(y,ow,'EntryRefs') if i!=g])
        elif sub=='LexSense.MorphoSyntaxAnalysis':
            v3=re.findall(G,v); users=lambda o,t:[i[:8] for i in o if o[i]['c']=='LexSense' and t in refs(o,i,'MorphoSyntaxAnalysis')]
            r=('msa in A',[ (t[:8],pos(x,t)) for t in refs(x,g,'MorphoSyntaxAnalysis')],'in B',[(t[:8],pos(y,t),users(y,t),t in x) for t in refs(y,g,'MorphoSyntaxAnalysis')],'mentioned',[(t[:8],t in x and pos(x,t),t in y and pos(y,t),users(x,t)) for t in v3])
        elif sub=='PartOfSpeech.Abbreviation': r=('POS in A',inA,'values',v[:120],'name B',[k[1]+':'+re.sub('<[^>]*>','',v.decode()).strip() for k,v in P(y,g).items() if k[0]=='Name'])
        elif sub=='LexEntry.Pronunciations': r=('A',len(ch(x,g,'Pronunciations')),'B',[(i[:8],i in x) for i in ch(y,g,'Pronunciations')],'sync',v.split('|')[-1][:60])
        elif sub.startswith('LexEntry.HomographNumber') or 'DateModified' in sub: r=('num A',P(x,g).get(('HomographNumber',''),b'-')[-10:],'num B',P(y,g).get(('HomographNumber',''),b'-')[-10:],v[:80])
        elif sub=='CmTranslation.Type': r=('A',inA,refs(y,g,'Type'),v[:140])
        elif sub.startswith('CmPossibilityList'): 
            a,b=ch(x,g),ch(y,g); r=('new in B',[(i[:8],b.index(i)) for i in b if i not in a],'gone',[i[:8] for i in a if i not in b],'len',len(a),len(b),'after',[ (i[:8]) for i in re.findall(G,v.split('|')[-1])][-4:])
        elif sub.startswith('WfiMorphBundle') and g in x and g in y:
            sn=refs(x,g,'Sense'); r=('sense',[(i[:8],'moved' if i in x and i in y and x[i]['entry']!=y[i]['entry'] else 'NOT moved',i in y and y[i]['entry'][:8],'entry new' if i in y and y[i]['entry'] not in x else 'entry old') for i in sn],v[:140])
        elif sub.startswith('LexEntry.AlternateForms'): r=('entry in A',inA,'senses moved in',[i[:8] for i in y if y[i]['c']=='LexSense' and y[i]['entry']==g and i in x and x[i]['entry']!=g],'B allomorphs',len(ch(y,g,'AlternateForms')),v[-80:])
        else: r=('??',v[:300])
        print('  ',k,sub,g[:40],'of',ow[:8],r)
if __name__=='__main__':
    for c in sys.argv[1:] or [c for c,r in parse.res.items() if r[0]=='Failed' or r[1]]: why(c)
