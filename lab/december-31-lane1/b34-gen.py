import subprocess,re,sys
R='/home/user/wt/batch34'
g=lambda *a: subprocess.run(['git','-C',R,*a],capture_output=True,text=True).stdout.strip()
have=set(g('rev-list','HEAD').split()); old=set(g('rev-list','0c1b4beaa').split())
refs=dict((b.split(' ')[1][len('refs/remotes/origin/claude/'):],b.split(' ')[0]) for b in g('for-each-ref','--format=%(objectname) %(refname)','refs/remotes/origin/claude/').split('\n'))
s=open('/tmp/run/cur34.md').read()
known=set()
print('CHANGED')
for l in s.split('\n'):
    m=re.match(r'^\| (#\d+|none) \| `claude/([^`]+)`[^|]*\| (\w{9}) \|$',l)
    if not m: continue
    k,b,c=m.groups(); known.add(b)
    if k=='none' or b not in refs: continue
    chain=g('rev-list','--first-parent','-80','origin/claude/'+b).split()
    n=next((x for x in chain if x in have),None)
    if n and not n.startswith(c) and n not in old: print(f'| {k} | `claude/{b}` | {c} | {n[:9]} |'+('' if chain[0]==n else f'  <- branch is at {chain[0][:9]}'))
print('NEW')
for b,h in sorted(refs.items()):
    if b in known: continue
    if h in have and h not in old: print(b,h[:9])
