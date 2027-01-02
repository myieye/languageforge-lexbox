# kill device A as soon as the received commits are stored, and say how long after that the sync would have gone on
import sqlite3,subprocess,sys,time,os,signal
d,p=('A',5740) if sys.argv[1]=='A' else ('B',5741); mode=sys.argv[2]
c=sqlite3.connect(f'file:/tmp/bp/T/worlds/big/{d}/projects/lab.sqlite?mode=ro',uri=True,isolation_level=None)
n=lambda:c.execute('select count(*) from Commits').fetchone()[0]
subprocess.run(['curl','-s',f'http://localhost:{p}/api/mini-lcm/Harmony/lab/entries?count=1'],stdout=subprocess.DEVNULL)
b=n(); t=time.time(); q=subprocess.Popen(['curl','-s','-X','POST',f'http://localhost:{p}/api/test/lab/lab-http?url=http://127.0.0.1:5748'],stdout=subprocess.PIPE)
while n()==b and q.poll() is None: time.sleep(.01)
t1=time.time()
if mode=='kill': os.kill(int(open(f'/tmp/bp/{d}.pid').read()),signal.SIGKILL)
q.wait(); print('stored after %.1f s, ended %.1f s later'%(t1-t,time.time()-t1),b,n(),'unread',c.execute('select count(*) from UnreadComments').fetchone(),'comments',c.execute('select count(*) from UserComments').fetchone())
