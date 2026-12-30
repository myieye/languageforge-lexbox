import json
s=open('/tmp/run/cur.md').read(); rows=open('/tmp/run/b26-rows.md').read()
add,chg=rows.split('Rows whose commit changes:')
new=[l for l in add.split('\n') if l.startswith('| #') or l.startswith('| none')]
miss=[]
for l in chg.split('\n'):
    if not l.startswith('| #'): continue
    n,b,o,c=[x.strip() for x in l.strip('| ').split('|')]
    ls=[x for x in s.split('\n') if x.startswith(f'| {n} |')]
    if len(ls)!=1: miss.append((n,len(ls))); continue
    p=ls[0].split('|'); p[-2]=f' {c} '; s=s.replace(ls[0],'|'.join(p),1)
ls=[l for l in s.split('\n') if l.startswith('| #354 |')]; assert len(ls)==1
s=s.replace(ls[0],ls[0]+'\n'+'\n'.join(new),1)
a='**The sync checks have far fewer known failures now.**'; assert s.count(a)==1
s=s.replace(a,open('/tmp/run/b26-section.md').read().strip()+'\n\n'+a)
b='**Changed since the last review:** 5f0d5495a:'; assert s.count(b)==1
s=s.replace(b,'**Changed since the last review:** 0f5bfe3a7: '+open('/tmp/run/b26-changed.md').read().strip()+'\n\nBefore that: 5f0d5495a:')
print('missing',miss,len(s)); json.dump({'body':s},open('/tmp/run/cur.json','w'))
x='Before that: 5f0d5495a: batch twenty-five:'; assert s.count(x)==1,s.count(x)
s=s.replace(x,"Before that: 5f0d5495a: (CI there: Harmony, UI and server integration tests green; one API test failed once and never again in over 100 tries, cause not found; the word list drew only four rows beside the question for new people, a real fault, fixed since; the sync checks listed known failures that were gone.) batch twenty-five:")
json.dump({'body':s},open('/tmp/run/cur.json','w'))
