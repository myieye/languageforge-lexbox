"""Raw .fwdata compare, no liblcm: python3 fwdiff.py old new [--dates]"""
import sys,re
from lxml import etree
def load(p):
    r={}
    for rt in etree.parse(p,etree.XMLParser(huge_tree=True)).getroot():
        if rt.tag!='rt': 
            r[rt.tag]=('',{ '':etree.tostring(rt).decode().strip()}); continue
        props={}
        for c in rt:
            k=c.tag if c.tag!='Custom' else 'Custom:'+c.get('name')
            props[k]=re.sub(r'\s+',' ',etree.tostring(c,encoding='unicode')).strip()
        props['@owner']=rt.get('ownerguid') or ''
        r[rt.get('guid')]=(rt.get('class'),props)
    return r
a,b=load(sys.argv[1]),load(sys.argv[2]); dates='--dates' in sys.argv
for g in a.keys()-b.keys(): print('GONE',a[g][0],g,{k:v[:160] for k,v in a[g][1].items() if k not in('DateCreated','DateModified')})
for g in b.keys()-a.keys(): print('NEW ',b[g][0],g,{k:v[:260] for k,v in b[g][1].items() if k not in('DateCreated','DateModified')})
for g in a.keys()&b.keys():
    for k in sorted(a[g][1].keys()|b[g][1].keys()):
        x,y=a[g][1].get(k),b[g][1].get(k)
        if x!=y and (dates or not k.startswith('Date')): print('CHG ',a[g][0],g[:8],k,'\n    -',(x or 'ø')[:400],'\n    +',(y or 'ø')[:400])
