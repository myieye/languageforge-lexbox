import json,re,subprocess
def gh(*a,inp=None):
    r=subprocess.run(['gh','api',*a],input=inp,capture_output=True,text=True)
    if r.returncode: raise SystemExit(r.stderr)
    return r.stdout
P='repos/myieye/languageforge-lexbox/pulls/'
def body(n): return json.loads(gh(P+str(n)))['body']
def save(n,b,old,**k):
    open(f'/tmp/run/gap/backup/L{n}-before-desc.md','a').write(old+'\n=====\n'); gh('-X','PATCH',P+str(n),'--input','-','--jq','.number',inp=json.dumps(dict(body=b,**k))); print('ok',n)
def changed(n,t):
    b=body(n)
    m=re.search(r'^\*\*Changed since the last review:\*\*[ ]*(.*)$',b,re.M)
    if t in b: return
    if not m: print('no line in',n); return
    o=m.group(1).strip().rstrip('\r'); new='**Changed since the last review:** '+t+('' if o.lower().rstrip('.') in ('nothing','') else ' Before that: '+o)
    save(n,b[:m.start()]+new+b[m.end():],b)
def table(rows):
    return '### Review record\n\n| Review | Done | At commit | Result |\n| --- | --- | --- | --- |\n'+'\n'.join('| '+' | '.join(r)+' |' for r in rows)
