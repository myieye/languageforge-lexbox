import sys,os
from lxml import etree
r=etree.parse(sys.argv[1]).getroot(); o={x.get('guid').lower():x for x in r if x.tag=='rt'}; bad=0
for g,x in o.items():
    ow=x.get('ownerguid')
    if ow and ow.lower() not in o: print('NO OWNER',x.get('class'),g); bad+=1
    for s in x.iter('objsur'):
        t=s.get('guid').lower()
        if t not in o: print('DANGLING',x.get('class'),g[:8],s.getparent().tag,t); bad+=1
        elif s.get('t')=='o' and (o[t].get('ownerguid') or '').lower()!=g: print('OWNER?',x.get('class'),g[:8],s.getparent().tag,t); bad+=1
d=os.path.join(os.path.dirname(sys.argv[1]),'LinkedFiles')
used={s.get('guid').lower() for y in o.values() if y.get('class')=='LexSense' for s in y.findall('MorphoSyntaxAnalysis/objsur')}
for g,x in o.items():
    if x.get('class')=='CmFile':
        n=x.find('InternalPath/Uni').text
        if not os.path.exists(os.path.join(d,n)): print('NO FILE',ascii(n)); bad+=1
    if x.get('class') in('MoStemMsa','MoUnclassifiedAffixMsa'):
        if g not in used: print('unused msa',g[:8])
print('objects',len(o),'bad',bad)
