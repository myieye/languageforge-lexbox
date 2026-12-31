# describes each commit by what was edited, per entry; writes features only, no texts
import subprocess,collections,json,re,sys
import xml.etree.ElementTree as ET
from concurrent.futures import ProcessPoolExecutor
HG=['nice','/tmp/run/r2/bin/Mercurial/hg','-R','/tmp/SyncChecks/cache/elawa-dev-flex']
rows=[l.rstrip('\n').split('\t') for l in open('/home/user/wt/replays2/backend/FwLite/SyncChecks/Replay/elawa-dev-flex.tsv')]
def hg(*a): return subprocess.run(HG+list(a),capture_output=True).stdout
def canon(e): return ET.tostring(e).strip()
def load(rev,files):
    import tempfile,os,shutil
    o={}; d=tempfile.mkdtemp()
    if files: hg('cat','-r',rev,'-o',d+'/%d/%s',*['path:'+f for f in files])
    for r,_,fs in os.walk(d):
        for f in fs:
            try: walk(ET.parse(os.path.join(r,f)).getroot(),None,None,None,o)
            except ET.ParseError: pass
    shutil.rmtree(d); return o
def walk(el,owner,prop,entry,o):
    g=el.get('guid')
    if g and el.tag not in('objsur','refseq','refcol','refatom'):
        c=el.get('class') or el.tag
        if c=='LexEntry': entry=g
        rec=o[g]=dict(c=c,owner=owner,prop=prop,entry=entry,p={},order=collections.defaultdict(list))
        for p in el:
            name='Custom' if p.tag=='Custom' else p.tag
            if name in('DateModified','DateCreated'): continue
            for ch in p:
                cg=ch.get('guid')
                if cg and ch.tag not in('objsur','refseq','refcol','refatom'):
                    rec['order'][name].append(cg); walk(ch,g,name,entry,o)
                elif ch.get('ws') and ch.tag in('AUni','AStr'): rec['p'][(name,ch.get('ws'))]=canon(ch)
                else: rec['p'][(name,'')]=rec['p'].get((name,''),b'')+canon(ch)
            if not len(p): rec['p'][(name,'')]=repr(sorted(p.attrib.items())).encode()+(p.text or '').strip().encode()
    else:
        for ch in el: walk(ch,owner,prop,entry,o)
def ws(w): return '' if not w else 'audio' if 'audio' in w else 'x' if '-' in w else 'plain'+('en' if w=='en' else '')
def describe(row):
    b,a,_=row
    files=[f for f in hg('status','--rev',b,'--rev',a,'-n').decode(errors='replace').split('\n') if f and re.search(r'^Linguistics/(Lexicon|Morph|Reversal)',f)]
    x,y=load(b,files),load(a,files); ents=collections.defaultdict(set); tot=collections.Counter()
    for g in x.keys()|y.keys():
        p,q=x.get(g),y.get(g); r=q or p; c=r['c']; ev=set()
        par=(q or p); pc=(y if q else x).get(par['owner'],{}).get('c','')
        path=f"{pc}>{c}" if c=='LexSense' else c
        if not p: ev.add(path+' new'+('' if r['owner'] and r['owner'] not in x else ' in old'))
        elif not q: ev.add(path+' gone'+('' if r['owner'] in y else ' with owner'))
        else:
            if p['owner']!=q['owner']: ev.add(path+' moved'+(' other entry' if p['entry']!=q['entry'] else '')+(' new owner' if q['owner'] not in x else '')+(' old owner gone' if p['owner'] not in y else ''))
            for k in p['p'].keys()|q['p'].keys():
                u,v=p['p'].get(k),q['p'].get(k)
                if u!=v: ev.add(f"{c}.{k[0]}[{ws(k[1])}] "+('set' if u is None else 'cleared' if v is None else 'changed'))
            for k in p['order'].keys()&q['order'].keys():
                s,t=[i for i in p['order'][k] if i in q['order'][k]],[i for i in q['order'][k] if i in p['order'][k]]
                if s!=t: ev.add(f"{c}.{k} reordered")
        for e in ev: tot[e]+=1
        for z in {p and p['entry'],q and q['entry']}: 
            if z: ents[z]|=ev
    combos=set()
    for z,s in ents.items():
        if s: combos.add('|'.join(sorted(s))[:2000])
    pairs=set()
    for s in ents.values():
        s=sorted(s)
        pairs|={u+' & '+v for i,u in enumerate(s) for v in s[i+1:]}
    return a,dict(tot),sorted(pairs),len(ents)
if __name__=='__main__':
    out={}
    with ProcessPoolExecutor(2) as ex:
        for a,t,p,n in ex.map(describe,rows,chunksize=4):
            out[a]=dict(tot=t,pairs=p,n=n)
            if len(out)%50==0: print(len(out),flush=True)
    json.dump(out,open('/tmp/run/r2/content.json','w'))
