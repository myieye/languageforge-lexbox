"""rows.py [--write]: sets the row "In the combined branch" of every review record from git. Changes no other line."""
import json,re,subprocess,sys,os
R='/home/user/languageforge-lexbox';E='origin/claude/everything';B='/tmp/run/gap/backup'
def g(*a): return subprocess.run(['git','-C',R,*a],capture_output=True,text=True).stdout.strip()
def pages(repo):
    s=subprocess.run(['gh','api','--paginate',f'repos/myieye/{repo}/pulls?state=open&per_page=100'],capture_output=True,text=True,check=True).stdout
    d=json.JSONDecoder();i=0;o=[]
    while i<len(s):
        while i<len(s) and s[i].isspace(): i+=1
        if i<len(s): x,i=d.raw_decode(s,i);o+=x
    return o
replaced={**{n:'#283, #284, #285, #288 and #298' for n in (154,168,177,224,255,256,268,273,280)},96:'#296',73:'#162',74:'#133',13:'#181',109:'#281',69:'#173',88:'#193 and #290'}
g('fetch','-q','origin');g('fetch','-q','https://github.com/myieye/harmony','+refs/heads/*:refs/hpr/*')
at=g('rev-parse','--short=9',E);inside=set(g('rev-list',E).split())
def cover(base,commit):
    """share of the lines that base...commit adds which backend/harmony of #149 has"""
    cur=None;t=h=0;have=set()
    for l in g('diff','-U0',f'{base}...{commit}','--','src','*.md').split('\n'):
        if l.startswith('+++ '): cur=l[6:]; have={x.strip() for x in g('show',f'{E}:backend/harmony/{cur}').split('\n')}
        elif l.startswith('+') and len(l.strip())>12: t+=1; h+=l[1:].strip() in have
    return h/t if t else 0
write='--write' in sys.argv;only=[a for a in sys.argv[1:] if a[0] in 'LH'];log=[]
os.makedirs(B,exist_ok=True)
for repo in ('languageforge-lexbox','harmony'):
    k='L' if repo[0]=='l' else 'H';ps=pages(repo)
    f=f'{B}/{repo}-{at}.json'
    if write and not os.path.exists(f): json.dump([{'number':p['number'],'body':p['body']} for p in ps],open(f,'w'))
    heads={p['number']:p['head']['sha'] for p in ps}
    for p in ps:
        n=p['number'];body=p['body'] or '';ref=p['base']['ref']
        if n==149 and k=='L' or only and f'{k}{n}' not in only: continue
        m=re.findall(r'^\|[ \t]*In the combined branch[ \t]*\|[^\r\n]*$',body,re.M)
        if len(m)!=1: continue
        c=[x.strip() for x in m[0].strip().strip('|').split('|')];c+=['']*(4-len(c));old='|'.join(c[3:]).strip().strip('|').strip().rstrip('.')
        old=re.sub(r'^(?:in #149 at [0-9a-f]{9}(?:, its newest commit)?|not in #149 at [0-9a-f]{9})(?:, without its \d+ newest commits?)?(?:\. (?:Earlier|Elsewhere): )?','',old) if ' at '+'' in old and re.search(r'its newest commit|without its|^not in #149 at',old) else old
        base='origin/'+ref if k=='L' else 'refs/hpr/'+ref
        head=p['head']['sha'];anc=set(g('rev-list',head).split());below=[h for m,h in heads.items() if m!=n and m!=149 and h!=head and h in anc]
        own=g('rev-list','--topo-order',head,'^'+base,*('^'+h for h in below)).split()
        has=next((x for x in own if x in inside),None);new=len([x for x in own if x not in inside])
        if k=='H':
            # Harmony's commits were often copied into backend/harmony, not merged
            for i,x in enumerate(own):
                if x in inside or cover(base,x)>=.97: has,new=x,len(g('rev-list','--no-merges',head,'^'+x,'^'+base).split()); break
                if i>14: break
        stale=re.search(r'(?i)not in (it|#149|claude/everything)|not yet|waiting|still running|CI started|CI was only|no CI|pending|never|partly|applies there|only on|built on top',old)
        if k=='L' and n in replaced and has: done,com,res='no','',f'replaced by {replaced[n]}. Its commits are in the history of #149, its code is not'
        elif has: done,com='yes',has[:9];res=f'in #149 at {at}, '+('its newest commit' if not new else f'without its {new} newest commit'+'s'*(new>1))+(f'. Earlier: {old}' if old and not stale else '')
        else: done,com='no','';res=f'not in #149 at {at}'+(f'. Elsewhere: {old}' if old else '')
        row=f'| In the combined branch | {done} | {com} | {res} |'
        nb=body.replace(m[0],row,1)
        log.append((k+str(n),c[1],c[2][:12],done,com,new,res[:120],nb!=body))
        a,b=body.split('\n'),nb.split('\n');assert len(a)==len(b) and sum(x!=y for x,y in zip(a,b))<=1
        if write and nb!=body:
            # somebody else can have edited it since the list was read
            now=json.loads(subprocess.run(['gh','api',f'repos/myieye/{repo}/pulls/{n}'],capture_output=True,text=True,check=True).stdout)['body']
            if now.count(m[0])!=1: log.append((k+str(n),'FAILED','the row changed meanwhile')); continue
            nb=now.replace(m[0],row,1)
            r=subprocess.run(['gh','api','-X','PATCH',f'repos/myieye/{repo}/pulls/{n}','--input','-','--jq','.number'],input=json.dumps({'body':nb}),capture_output=True,text=True)
            if r.returncode: log.append((k+str(n),'FAILED',r.stderr[:200]))
open('/tmp/run/gap/rows.tsv','w').write('\n'.join('\t'.join(map(str,l)) for l in log))
