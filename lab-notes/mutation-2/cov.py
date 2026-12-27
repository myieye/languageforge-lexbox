"""cov.py : tests that reach each mutant, from cov.log (time id) and cov.trx (serial run)"""
import re,json,bisect,datetime as D,collections
t=open('cov.trx',encoding='utf-8-sig').read(); T=[]
import xml.etree.ElementTree as E
def ticks(s):
    m=re.match(r'(.*?)\.(\d+)(.*)',s); d=D.datetime.fromisoformat(m[1]+m[3]).astimezone(D.timezone.utc)
    return int((d.replace(tzinfo=None)-D.datetime(1,1,1)).total_seconds())*10**7+int((m[2]+'0000000')[:7])
for x in E.fromstring(t).iter('{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}UnitTestResult'):
    T.append((ticks(x.get('startTime')),ticks(x.get('endTime')),x.get('testName')))
T.sort(); starts=[a[0] for a in T]; cov=collections.defaultdict(dict); miss=0
for l in open('cov.log'):
    a,i=l.split(); a=int(a); k=bisect.bisect(starts,a)-1
    if k<0: miss+=1; continue
    # time is up to the next start, since the clocks of result and body differ a little
    n=T[k]; cov[i][n[2]]=(n[1]-n[0])/1e7
print(len(T),'tests',miss,'missed',len(cov),'covered')
json.dump(cov,open('cov.json','w'))
allids=[i for f in('hand/merge.map','hand/msync.map') for i in json.load(open(f))]
print('uncovered',[i for i in allids if i not in cov])
q=collections.Counter()
for i,c in cov.items(): q[min(len(c)//20*20,400)]+=1
print(sorted(q.items())); print(T[0],T[1])
