# trace.py <commit> [guid...]: the objects of the findings before and after, without texts
import sys,re,os,subprocess,hashlib,glob,xml.etree.ElementTree as ET
sys.path.insert(0,'/tmp/run/r2')
import content,parse
D='/tmp/run/r2/arch/'
def arch(rev):
    if not os.path.isdir(D+rev): subprocess.run([content.HG[0],content.HG[1],'--cwd',content.HG[3]]+['archive','--rev',rev,'--exclude','path:LinkedFiles',D+rev],check=True)
    return D+rev
def loadall(rev):
    o={}; root=arch(rev)
    for f in glob.glob(root+'/Linguistics/**/*.*',recursive=True)+glob.glob(root+'/General/*')+glob.glob(root+'/Anthropology/*'):
        if os.path.isfile(f):
            try: content.walk(ET.parse(f).getroot(),None,None,None,o)
            except ET.ParseError: pass
    return o
def show(b,ox):
    s=re.sub(rb'<(Run|AStr|AUni)([^>]*)>([^<]*)',lambda m:b'<'+m[1]+m[2]+b'>T%d#'%len(m[3])+hashlib.md5(m[3]).hexdigest()[:5].encode(),b).decode()
    s=re.sub(r'guid="([0-9a-f-]{36})"',lambda m:f'{m[1][:8]}({ox.get(m[1],{}).get("c","?")})',s)
    return s[:260]
def dump(name,o,g,depth=0):
    r=o.get(g)
    if not r: print(' '*depth,name,g[:8],'absent'); return
    ow=o.get(r['owner'],{})
    print(' '*depth,name,r['c'],g[:8],'in',ow.get('c'),str(r['owner'])[:8],r['prop'])
    for k,v in sorted(r['p'].items()): print(' '*depth,'   ',k,show(v,o))
    for k,v in r['order'].items(): print(' '*depth,'   ',k,'>',[(i[:8],o[i]['c']) for i in v][:12])
before={r[1]:r[0] for r in content.rows}
def pair(c): return loadall(before[c]),loadall(c)
if __name__=='__main__':
    c=sys.argv[1]; x,y=pair(c)
    gs=sys.argv[2:]
    if not gs:
        for l in parse.res[c][2]:
            print(l[:300])
            for g in re.findall(r'[0-9a-f]{8}-[0-9a-f-]{27}',l)[:2]:
                if g not in gs: gs.append(g)
    full=set(x)|set(y)
    for g in gs[:12]:
        g=next((f for f in full if f.startswith(g)),g); dump('A',x,g); dump('B',y,g)
