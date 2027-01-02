import json,urllib.parse,urllib.request,time,os
T=os.path.dirname(os.path.abspath(__file__)); es=json.load(open(T+'/big.json'))['Entries']
B='http://localhost:5390/api/mini-lcm/Harmony/big/'
def get(p,**q):
    t=time.time(); r=json.load(urllib.request.urlopen(B+p+'?'+urllib.parse.urlencode(q))); return r,round((time.time()-t)*1000)
pos={p['name']['en']:p['id'] for p in get('parts-of-speech')[0]}
S=lambda e:e['Senses']
hw=lambda e:e['CitationForm'].get('seh') or e['LexemeForm'].get('seh') or ''
C=[('missing pos','Senses.PartOfSpeechId=',lambda e:any(not s['PartOfSpeechId'] for s in S(e))),
('missing dom','Senses.SemanticDomains=null',lambda e:any(not s['SemanticDomains'] for s in S(e))),
('noun','Senses.PartOfSpeechId='+pos['Noun'],lambda e:any(s['PartOfSpeechId']==pos['Noun'] for s in S(e))),
('dom2 exact','Senses.SemanticDomains.Code=2',lambda e:any(d['Code']=='2' for s in S(e) for d in s['SemanticDomains'])),
('dom2 sub','Senses.SemanticDomains.Code^2',lambda e:any(d['Code'].startswith('2') for s in S(e) for d in s['SemanticDomains'])),
('missing ex','Senses.ExampleSentences=null',lambda e:any(not any(sp['Text'].strip() for x in s['ExampleSentences'] for t in x['Sentence'].values() for sp in t['Spans']) for s in S(e))),
('missing pics','Senses.Pictures=null',lambda e:any(not s['Pictures'] for s in S(e))),
('lex contains é','LexemeForm[seh]=*é',lambda e:'é' in e['LexemeForm'].get('seh','')),
('lex empty','LexemeForm[seh]=',lambda e:not e['LexemeForm'].get('seh')),
('gloss empty','Senses.Gloss[en]=',lambda e:any(not s['Gloss'].get('en') for s in S(e)))]
for n,g,f in C:
    try: r,ms=get('entries/count',GridifyFilter=g)
    except Exception as x: r,ms=str(x),0
    print(n,'api',r,'truth',sum(map(f,es)),f'{ms}ms')
print(get('entries/count',search='mba'))
