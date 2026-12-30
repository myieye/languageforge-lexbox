"""Run in a worktree while merging: joins conflicted .po files"""
import subprocess,re
g=lambda *a:subprocess.run(['git',*a],capture_output=True).stdout.decode('utf8')
fs=[f for f in g('diff','--name-only','--diff-filter=U').split() if f.endswith('.po')]
def ents(t):
    o={}
    for b in t.strip().split('\n\n'):
        m=re.search(r'^(?:msgctxt[^\n]*\n)?msgid (?:"[^\n]*"\n?)+(?:msgid_plural (?:"[^\n]*"\n?)+)?',b,re.M)
        o[m.group(0) if m else b]=b
    return o
for f in fs:
    a,b=ents(g('show',':2:'+f)),ents(g('show',':3:'+f))
    empty=lambda x:re.search(r'^msgstr ""\s*$(?!\n")',x,re.M)
    for k,v in b.items():
        if k not in a or (empty(a[k]) and not empty(v)): a[k]=v
    open(f,'w').write('\n\n'.join(a.values())+'\n'); subprocess.run(['git','add',f])
print('left',g('diff','--name-only','--diff-filter=U').split())
