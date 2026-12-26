import sys; sys.path.insert(0,'/tmp/claude-0/-home-user/ace26d35-145a-5ae7-83d6-1f7c3967a5bf/scratchpad')
from r2kill import *
root=tempfile.mkdtemp(prefix='r2cut-',dir='/var/tmp'); p=Proj(root,9)
p.theirs(True,3,1000000); p.ours()
rc,out=p.drv('sr',kill={'on':'updatestate','nth':1,'ms':2}); print(rc,out[-100:],os.path.exists(p.fw+'/.hg/updatestate'),hg(p.fw,'log','-G','-T','{rev} {desc|firstline}'))
os.makedirs(p.fw+'/LinkedFiles/Pictures',exist_ok=True)
f=p.fw+'/LinkedFiles/Pictures/t1.png'; open(f,'wb').write(b'cut')
print(hg(p.fw,'status'))
rc,out=p.drv('recover'); print(rc,out[-600:] if rc else out[-20:]); print('status',hg(p.fw,'status'))
for i in (1,2):
    rc,out=p.drv('sr'); print(rc,[l[:300] for l in out.split('\n') if 'ERR' in l or 'WARN' in l or 'Sync' in l])
h=p.hubfiles(); print({k:(os.path.getsize(h+'/'+k) if os.path.exists(h+'/'+k) else None,os.path.getsize(p.fw+'/'+k) if os.path.exists(p.fw+'/'+k) else None) for k in p.pics},p.has('ours, new'),p.has('theirs, new'))
print(hg(p.hub,'log','-G','-T','{rev} {desc|firstline}')); p.close(); shutil.rmtree(root)
