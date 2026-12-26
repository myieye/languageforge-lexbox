# kill during clone, then what the worker does: recover, clone if there is no fwdata
import sys; sys.path.insert(0,'/tmp/claude-0/-home-user/ace26d35-145a-5ae7-83d6-1f7c3967a5bf/scratchpad')
from r2kill import *
start,n,step=map(int,sys.argv[1:4])
for seed in range(start,start+n*step,step):
    r=random.Random(seed); root=tempfile.mkdtemp(prefix=f'r2c-{seed}-',dir='/var/tmp'); p=Proj(root,seed); bad=[]
    p.theirs(True,150,500000); shutil.rmtree(p.fw); 
    ms=r.randrange(600,9000); rc,out=p.drv('clone',kill={'ms':ms}); last=[l for l in out.split('\n') if l.strip()][-1:]
    st=(sorted(os.listdir(p.fw+'/.hg')) if os.path.exists(p.fw+'/.hg') else os.path.exists(p.fw),os.path.exists(p.fd))
    rc,out=p.drv('recover'); rec=out.strip().split('\n')[-1][-200:]
    if rc: bad.append('recover failed '+out[-400:])
    elif not os.path.exists(p.fd):
        rc,out=p.drv('clone'); 
        if rc or not os.path.exists(p.fd): bad.append('clone failed '+out[-300:]+str(os.listdir(root+'/headless')))
    if not bad:
        rc,out=p.drv('sr')
        if 'Sync success' not in out: bad.append('sr failed '+out[-300:])
        if not p.has('theirs, new'): bad.append('theirs')
        if any(not os.path.exists(p.fw+'/'+k) for k in p.pics): bad.append('pics')
    p.close(); print(seed,ms,'BAD' if bad else 'ok',str(st)[:300],last,rec,bad,flush=True)
    if not bad: shutil.rmtree(root)
