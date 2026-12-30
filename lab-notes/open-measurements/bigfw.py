"""Every LexEntry of a .fwdata N times, with what it owns."""
import re,sys,uuid,random
p,N=sys.argv[1],int(sys.argv[2]); random.seed(4)
t=open(p,encoding='utf-8-sig').read()
i=t.index('<rt '); j=t.rindex('</rt>')+5; head,tail=t[:i],t[j:]
rts=re.findall(r'<rt .*?</rt>|<rt [^>]*/>',t[i:j],re.S)
o={};kids={}
for r in rts:
    a=r[:r.index('>')]; g=re.search(r'guid="([^"]+)"',a).group(1).lower(); ow=re.search(r'ownerguid="([^"]+)"',a); cl=re.search(r'class="([^"]+)"',a).group(1)
    o[g]=(cl,r)
    if ow: kids.setdefault(ow.group(1).lower(),[]).append(g)
ent=[g for g,(c,_) in o.items() if c=='LexEntry']
tree=[];st=list(ent)
while st: g=st.pop(); tree.append(g); st+=kids.get(g,[])
print(len(rts),len(ent),len(tree))
src=''.join; ts=set(tree); G=re.compile(r'[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}')
CONS=['b','ch','d','f','g','k','l','m','mb','n','nd','ng','ny','p','r','s','t','w','z']
with open(p,'w',encoding='utf-8') as f:
    f.write(head); f.write('\n'.join(rts))
    for n in range(1,N):
        m={g:str(uuid.UUID(int=random.getrandbits(128),version=4)) for g in tree}; pre=CONS[n%19]+'aeiou'[(n//3)%5]
        for g in tree:
            c,r=o[g]; r=G.sub(lambda z:m.get(z.group().lower(),z.group()),r)
            if c.startswith('Mo'): r=re.sub(r'(<Form>.*?</Form>)',lambda z:re.sub(r'(<AUni ws="seh">)',lambda y:y.group(1)+pre,z.group(1)),r,flags=re.S)
            if c=='LexEntry': r=re.sub(r'(<CitationForm>.*?</CitationForm>)',lambda z:re.sub(r'(<AUni ws="seh">)',lambda y:y.group(1)+pre,z.group(1)),r,flags=re.S)
            f.write('\n'+r)
    f.write(tail)
