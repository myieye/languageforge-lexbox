import json,sys
d=json.load(open(sys.argv[1])); want=sys.argv[2:]
t=lambda v: '' if not v else {k:(x if isinstance(x,str) else ''.join(s['Text'] for s in (x.get('Spans') or []))) for k,x in v.items()} if isinstance(v,dict) and 'Spans' not in v else v
def cf(c): return [t(x) for x in ((c or {}).get('Texts') or {}).values()]
for e in d['Entries']:
    w=(e['LexemeForm'].get('seh') or '')
    if want and w not in want: continue
    print('##',w,t(e['LexemeForm']),'cit',t(e['CitationForm']),'note',t(e['Note']),'cf',cf(e.get('CustomFields')),'hom',e.get('HomographNumber'),'comp',[c.get('ComponentHeadword') for c in e['Components']],'cplx',[c.get('ComplexFormHeadword') for c in e['ComplexForms']],'varOf',[c.get('MainHeadword') for c in e.get('VariantOf',[])],'vars',[c.get('VariantHeadword') for c in e.get('Variants',[])],'allo',[t(a.get('Form')) for a in e.get('Allomorphs') or []])
    par={s['Id']:s.get('ParentSenseId') for s in e['Senses']}
    for s in e['Senses']:
        n=0;x=s['Id']
        while par.get(x): n+=1;x=par[x]
        print('  '+'  '*n+'-',t(s['Gloss']),'| def',t(s['Definition']),'| pos',(s.get('PartOfSpeech') or {}).get('Name',{}).get('en'),'dom',[q['Code'] for q in s['SemanticDomains']],'pics',len(s['Pictures']),'cf',cf(s.get('CustomFields')),'ex',[(t(x['Sentence']),len(x['Translations'])) for x in s['ExampleSentences']])
