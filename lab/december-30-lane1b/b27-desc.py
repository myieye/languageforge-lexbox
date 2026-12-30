import json
s=open('/tmp/run/cur.md').read(); rows=open('/tmp/run/b27-rows.md').read()
add,chg=rows.split('Rows whose commit changes:')
import re
sq=lambda l:'| '+' | '.join(x.strip() for x in l.strip().strip('|').split('|'))+' |'
new=[sq(l) for l in add.split('\n') if l.startswith('| #') or l.startswith('| none')]
miss=[]
for l in chg.split('\n'):
    if not l.startswith('| #'): continue
    n,b,o,c=[x.strip() for x in l.strip('| ').split('|')]
    ls=[x for x in s.split('\n') if x.startswith(f'| {n} |')]
    if len(ls)!=1: miss.append((n,len(ls))); continue
    p=ls[0].split('|'); p[-2]=f' {c} '; s=s.replace(ls[0],'|'.join(p),1)
ls=[l for l in s.split('\n') if l.startswith('| #383 |')]; assert len(ls)==1
s=s.replace(ls[0],ls[0]+'\n'+'\n'.join(new),1)
a='**The sync checks have far fewer known failures now.**'; assert s.count(a)==1
s=s.replace(a,open('/tmp/run/b27-section.md').read().strip()+'\n\n'+a)
c=open('/tmp/run/b27-changed.md').read().strip()
ci="**CI on `claude/lab-batch27` at fd4631181,** one commit before the final state: the API run and the kind run with all E2E tests are green. FwLite was red in `RandomMoves(seed: 3)`, corrected in 0937bfb64, and in three WebKit tests that failed on both tries and are being traced: `photo-and-sound-in-list.test.ts:108`, `list-state.test.ts:475` and `word-shown-as.test.ts:56`. **Known faults in this state, already fixed elsewhere and coming with batch twenty-eight:** restoring a word can lose links whose meaning or word changed meanwhile, a picture put first in FieldWorks can go last, and on the page for adding words and in tasks a colleague's text could be overwritten."
old='(from the log, the new CI run has to show it)'; assert c.count(old)==1
c=c.replace(old,'(they are gone in the new kind run)')
b='**Changed since the last review:** 0f5bfe3a7: '; assert s.count(b)==1
s=s.replace(b,'**Changed since the last review:** 0937bfb64: '+c+' '+ci+'\n\nBefore that: 0f5bfe3a7: ')
print('missing',miss,len(s)); json.dump({'body':s},open('/tmp/run/cur.json','w'))
