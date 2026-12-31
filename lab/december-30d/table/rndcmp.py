import an,glob,os
# does S0 end up in M with the copy in the new word, or the other way round?
def kind(fs):
    if any(f.startswith("LOST S0@") for f in fs): return 'copy goes'
    if any(f.startswith('UNASKED copy of') and '@' in f and 'S0' not in f.split('@')[0] or f.startswith('UNASKED copy of g') for f in fs): return 'S0 goes'
    return '-'
names=['f1-*','rnd-f1-1','rnd-f1-2','rnd-f1-3','waits-*','f2-*','rnd-f2-1','rnd-f2-2','rnd-f2-3','after-*']
D=[an.rd([n]) for n in names]
ps=sorted({c for d in D for c in d if c.startswith('sense-to-new-word x')})
print(names)
for p in ps:
    k=[kind(d.get(p,[])) for d in D]
    if 'copy goes' in k: print(p,k)
