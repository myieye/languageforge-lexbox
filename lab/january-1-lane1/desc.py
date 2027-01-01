"""desc.py N PREV OLD FINAL CI: puts batch N into the description of #149. OLD: the commit of batch PREV. CI: a file with a paragraph about CI."""
import json,sys
n,prev,old,final,ci=sys.argv[1:6]; r='/tmp/run/'
s=open(r+'cur.md').read(); rows=open(f'{r}b{n}-rows.md').read()
i=rows.index('| Pull request | Branch | Old | New |') if '| Pull request | Branch | Old | New |' in rows else rows.index('Rows whose commit changes')
add,chg=rows[:i],rows[i:]
sq=lambda l:'| '+' | '.join(x.strip() for x in l.strip().strip('|').split('|'))+' |'
new=[sq(l) for l in add.split('\n') if l.startswith('| #') or l.startswith('| none')]
miss=[]
for l in chg.split('\n'):
    if not l.startswith('| #'): continue
    k,b,o,c=[x.strip() for x in l.strip('| ').split('|')]
    ls=[x for x in s.split('\n') if x.startswith(f'| {k} |') and '`claude/' in x and len(x.split('|'))==5]
    if len(ls)!=1: miss.append((k,len(ls))); continue
    p=ls[0].split('|'); p[-2]=f' {c} '; s=s.replace(ls[0],'|'.join(p),1)
a=f'| none | `claude/lab-batch{prev}`'
ls=[l for l in s.split('\n') if l.startswith(sys.argv[6] if len(sys.argv)>6 else a) and (len(sys.argv)>6 or ('lane' not in l and 'parts' not in l))]; assert len(ls)==1,ls
s=s.replace(ls[0],ls[0].replace(' (this state)','')+'\n'+'\n'.join(new),1)
a='**The sync checks have far fewer known failures now.**'; assert s.count(a)==1
s=s.replace(a,open(f'{r}b{n}-section.md').read().strip()+'\n\n'+a)
b=f'**Changed since the last review:** {old}: '; assert s.count(b)==1
s=s.replace(b,f'**Changed since the last review:** {final}: '+open(f'{r}b{n}-changed.md').read().strip()+' '+open(ci).read().strip()+f'\n\nBefore that: {old}: ')
print('missing',miss,'new',len(new),len(s)); json.dump({'body':s},open(r+'cur.json','w'))
