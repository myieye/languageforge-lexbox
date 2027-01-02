# first and later calls of one filter in a fresh process
import urllib.request,urllib.parse,time,sys,json
p,k=sys.argv[1],sys.argv[2]; T=lambda ws,o:f"Senses.ExampleSentences=null|Senses.ExampleSentences.{o}[{ws}]="
def get(path,**q):
  t=time.time(); r=urllib.request.urlopen(f"http://localhost:{p}/api/mini-lcm/{k}/{'fw' if k=='FwData' else 'crdt'}/{path}?"+urllib.parse.urlencode(q)).read(); return round((time.time()-t)*1000),r[:12].decode()
new=p=='18102'
get('entries/count'); get('entries/count',gridifyFilter='LexemeForm[sw]=zz')
for n,f in (('no part of speech','Senses.PartOfSpeechId='),('no example','Senses.ExampleSentences=null'),('no translation','Senses.ExampleSentences.Translations=null'),('task example',T('sw','ExistingSentence' if new else 'Sentence'))):
  l=[get('entries/count',gridifyFilter=f) for _ in range(4)]; print(p,k,n,[a for a,_ in l],l[0][1],flush=True)
for s in ('m','mb','k'):
  print(p,k,'search',s,[get('entries',search=s,sortField='SearchRelevance',count=50)[0] for _ in range(4)],flush=True)
