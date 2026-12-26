import sys; sys.path.insert(0,'/tmp/claude-0/-home-user/ace26d35-145a-5ae7-83d6-1f7c3967a5bf/scratchpad')
from r2kill import *
start,n,step=map(int,sys.argv[1:4])
MSG=['Executing: ci','Executing: merge','Executing: merge','Executing: update','Executing: update','Copying temporary fwdata','Copying temporary fwdata','Executing: pull','Executing: add','Executing: push','Checking project for merge']
for seed in range(start,start+n*step,step):
    r=random.Random(seed); root=tempfile.mkdtemp(prefix=f'r2k-{seed}-',dir='/var/tmp'); p=Proj(root,seed); bad=[]; info={}; t0=time.time()
    try:
        g=r.random()<.75; pics=r.choice([0,20,150]) if g else r.choice([20,150]); o=r.random()<.6
        p.theirs(g,pics); 
        if o: p.ours()
        if r.random()<.3:
            f=p.fw+'/LinkedFiles/Pictures/ours.png'; os.makedirs(os.path.dirname(f),exist_ok=True); b=r.randbytes(200000); open(f,'wb').write(b); p.pics['LinkedFiles/Pictures/ours.png']=hashlib.sha1(b).hexdigest(); p.drv('upload',f)
        x=r.random()
        if x<.45: kill={'on':r.choice(['updatestate','updatestate','size']),'nth':r.choice([1,1,1,2,3]),'ms':r.choice([0,1,3,8,20,50,100])}
        else: kill={'ms':r.randrange(500,26000)} if r.random()<.3 else {'after':r.choice(MSG),'ms':r.choice([r.randrange(0,60),r.randrange(300,800)])}
        info=dict(theirs=g,pics=pics,ours=o,upload=len(p.pics)>pics,kill=kill)
        rc,out=p.drv('sr',kill=kill); info['killed']=rc==-9; info['last']=[l for l in out.split('\n') if l.strip()][-1:][0][:70]
        st=hg(p.fw,'status','-mard',ok=False).split('\n'); info['state']=(hg(p.fw,'parents','-T','{rev} ',ok=False),os.path.exists(p.fw+'/.hg/updatestate'),len(st),os.path.getsize(p.fd))
        open(root+'/kill.log','w').write(out)
        if r.random()<.35:
            info['rekill']=r.randrange(300,6000); rc,out=p.drv('recover',kill={'ms':info['rekill']}); open(root+'/rekill.log','w').write(out)
        rc,out=p.drv('recover'); open(root+'/recover.log','w').write(out); info['recovered']='RECOVERED=True' in out
        if kill and rc==-9: pass
        if rc: bad.append('recover failed '+out[-300:])
        if not p.has(b'</languageproject>'.decode()): bad.append('fwdata broken after recover')
        info['size']=os.path.getsize(p.fd)
        un=hg(p.fw,'status','-un',ok=False).split(); info['untracked']=len(un)
        rc,out=p.drv('pending') 
        if 'Pulled=0' in out and 'Incoming=0' in out and 'Outgoing=0' in out and g and not p.has('theirs, new'): bad.append('STALE: sync would go on without theirs')
        rc,out=p.drv('sr'); open(root+'/sr.log','w').write(out)
        if 'Sync success' not in out or 'SUCCESS=True' not in out: bad.append('sr failed '+[l for l in out.split('\n') if 'ERR' in l][:1].__str__()[:300])
        if g and not p.has('theirs, new'): bad.append('theirs lost in fwdata')
        if o and not p.has('ours, new'): bad.append('ours lost in fwdata')
        h=p.hubfiles(); allx=''.join(open(os.path.join(d,x),errors='replace').read() for d,_,xs in os.walk(h) for x in xs if x.endswith('.lexdb'))
        if g and 'theirs, new' not in allx: bad.append('theirs lost in hub')
        if o and 'ours, new' not in allx: bad.append('ours lost in hub')
        for w,base in (('hub',h),('local',p.fw)):
            wrong=[k for k,v in p.pics.items() if not os.path.exists(base+'/'+k) or hashlib.sha1(open(base+'/'+k,'rb').read()).hexdigest()!=v]
            if wrong: bad.append(f'{w} pictures wrong: {len(wrong)}')
        if len(hg(p.hub,'heads','-t','-T','x'))!=1: bad.append('hub heads')
    except Exception as e: bad.append('EXC '+repr(e)[:300])
    p.close(); print(seed,'BAD' if bad else 'ok',f'{time.time()-t0:.0f}s',json.dumps(info),bad,flush=True)
    if not bad: shutil.rmtree(root)
    else: print('   kept',root,flush=True)
