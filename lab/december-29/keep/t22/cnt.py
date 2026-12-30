import sys
from lxml import etree
r=etree.parse(sys.argv[1],etree.XMLParser(huge_tree=True)).getroot()
o={x.get('guid'):x for x in r}
for e in r:
    if e.get('class')=='LexEntry':
        f=o[e.find('LexemeForm/objsur').get('guid')]; w=[a.text for a in f.findall('Form/AUni') if 'audio' not in a.get('ws')]
        c=[x.get('val') for x in e.findall('Custom') if x.get('name')=='Count']
        if not sys.argv[2:] or (w and w[0] in sys.argv[2:]): print(w,c,[t.tag for t in e if t.tag not in('Custom','LexemeForm','Senses','HomographNumber','DateCreated','DateModified')])
