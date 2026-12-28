"""cov3.py covS covL : tests that reach each mutant, from COVLOG files (time id) and cov.trx of serial runs. Writes covmap.json {id: {proj: {test: s}}}"""
import re,json,bisect,datetime as D,collections,sys,glob,os
import xml.etree.ElementTree as E
def ticks(s):
    m=re.match(r'(.*?)\.(\d+)(.*)',s); d=D.datetime.fromisoformat(m[1]+m[3]).astimezone(D.timezone.utc)
    return int((d.replace(tzinfo=None)-D.datetime(1,1,1)).total_seconds())*10**7+int((m[2]+'0000000')[:7])
out=json.load(open('covmap.json')) if os.path.exists('covmap.json') else {}
for d in sys.argv[1:]:
    T=[]
    for x in E.fromstring(open(d+'/cov.trx',encoding='utf-8-sig').read()).iter('{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}UnitTestResult'):
        if x.get('startTime'): T.append((ticks(x.get('startTime')),ticks(x.get('endTime')),x.get('testName')))
    T.sort(); starts=[a[0] for a in T]; cov=collections.defaultdict(dict)
    for i in out: out[i].pop(d,None)
    for f in glob.glob(d+'/*.cs'):
        for l in open(f):
            a,i=l.split(); k=bisect.bisect(starts,int(a))-1
            for n in ([T[k]] if k>=0 else []): cov[i][n[2]]=(n[1]-n[0])/1e7
    for i,c in cov.items(): out.setdefault(i,{})[d]=c
    print(d,len(T),'tests',len(cov),'mutants reached')
json.dump(out,open('covmap.json','w'))
