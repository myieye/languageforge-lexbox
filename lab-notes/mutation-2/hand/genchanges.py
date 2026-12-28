"""genchanges.py ROOT > area3.py : a lost field for each assignment in the change types, plus the list by hand below"""
import re,sys,glob,os
R=sys.argv[1]+'/'; skip='RepointChange|Undelete|MergeChange|TakeMerged|GiveBack|UndoSenseMerge|JsonPatchChange|EntryLinks'
H=eval(open('area3-hand.py').read()); L={}
rich=set('LexemeForm CitationForm LiteralMeaning Note Name Definition Gloss Sentence Caption Comment Form Description Abbreviation'.split())
for p in sorted(glob.glob(R+'LcmCrdt/Changes/**/*.cs',recursive=True)):
    f=p[len(R):]
    if re.search(skip,os.path.basename(p)) and f not in H: continue
    s=open(p,encoding='utf-8-sig').read(); items=[]; seen=set()
    body=re.sub(r'\[JsonConstructor\][^{]*\{.*?\n    \}',lambda m:'\n'*0,s,flags=re.S) if s.count('[JsonConstructor]')==1 else s
    for m in re.finditer(r'^( +)((?:entity\.)?)(\w+) = ([^\n=][^\n]*?)([,;])(?=\n)',body,re.M):
        ind,ent,name,val,end=m.groups()
        if name in('Id','EntityId','alreadyExists') or m[0].lstrip().startswith('var ') or len(ind) not in(8,12): continue
        old=m[0]+'\n'
        if s.count(old)!=1 or old in seen or any(o in old or old in o for o,_ in H.get(f,[])): continue
        seen.add(old)
        if end==';': new=f'{ind}if (!§) {ent}{name} = {val};\n'
        elif 'MultiString' in s and name in rich and re.search(r'(Multi|RichMulti)String\??( |> )'+name+r'\b',s): new=f'{ind}{name} = § ? new() : ({val}),\n'
        elif name in('Text','Name','Font') : new=f'{ind}{name} = § ? "" : ({val}),\n'
        else: new=f'{ind}{name} = § ? default! : {val if val.startswith("[") else "("+val+")"},\n'
        items.append((old,new))
    items+=H.pop(f,[])
    if items: L[f]=items
assert not H,H.keys()
print(repr(L))
