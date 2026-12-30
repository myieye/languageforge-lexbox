import re,sys
s=open(sys.argv[1],encoding='utf-8').read()
form={}
objs={m[1]:(m[0],m[2]) for m in re.finditer(r'<rt class="\w+" guid="([^"]+)"[^>]*>(.*?)</rt>',s,re.S)}
cls={g:re.match(r'<rt class="(\w+)"',v[0])[1] for g,v in objs.items()}
own={g:(re.search(r'ownerguid="([^"]+)"',v[0]) or [0,''])[1] for g,v in objs.items()}
def name(g):
    if g not in objs: return g[:8]
    if cls[g]=='LexSense': return 'sense '+(re.findall(r'<Gloss>.*?<AUni ws="en">(.*?)<',objs[g][1],re.S) or ['?'])[0]
    if cls[g]=='LexEntry':
        f=re.search(r'<LexemeForm>.*?guid="([^"]+)"',objs[g][1],re.S); return 'w:'+(re.findall(r'<AUni[^>]*>(.*?)<',objs[f[1]][1]) or ['?'])[0]
    return cls[g]
for g in objs:
    if cls[g]=='LexEntryRef': print(name(own[g]),'refs',[name(x) for x in re.findall(r'guid="([^"]+)"',(re.search(r'<ComponentLexemes>(.*?)</ComponentLexemes>',objs[g][1],re.S) or ['',''])[1])], 'type', re.findall(r'<RefType val="(\d)"',objs[g][1]))
