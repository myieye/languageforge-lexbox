import subprocess,random,os,sys,time,glob,shutil,collections,threading
dll,base,rounds,seed=sys.argv[1],sys.argv[2],int(sys.argv[3]),int(sys.argv[4])
R=random.Random(seed); shutil.rmtree(base,ignore_errors=True)
env=dict(os.environ,DOTNET_TieredPGO='0')
def run(*a): return subprocess.run(['dotnet',dll,*a],capture_output=True,text=True,env=env,cwd=os.path.dirname(dll))
p=run('init',base,'x'); assert p.returncode==0,p.stderr[-3000:]
stat=collections.Counter(); fails=collections.Counter()
class W:
  def __init__(s,n): s.n=n; s.start()
  def start(s):
    s.p=subprocess.Popen(['dotnet',dll,'work',base,s.n,str(R.randrange(1<<30))],stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,env=env,cwd=os.path.dirname(dll)); s.ev=threading.Event(); s.err=[]
    threading.Thread(target=s.read,args=(s.p,s.ev),daemon=True).start()
    threading.Thread(target=lambda p=s.p:s.err.append(p.stderr.read()),daemon=True).start()
  def read(s,p,ev):
    for l in p.stdout:
      if l=='SYNC\n': ev.set()
      elif l.startswith('DONE'):
        x=l.split(); stat['syncs']+=1; stat['sent']+=int(x[2]);stat['recv']+=int(x[3]);stat['failed']+=int(x[4])
      elif l.startswith('FAILED'): fails[l[:150]]+=1
media=base+'/stick/sim/media'
def files(partial=False):
  return [f for f in glob.glob(media+'/*/*',include_hidden=True) if partial or not os.path.basename(f).startswith('.partial')]
def tamper():
  fs=files()
  if not fs: return
  for f in R.sample(fs,min(len(fs),R.randint(1,3))):
    try:
      k=R.choice(['cut','cut','zero','long','del','junk']); n=os.path.getsize(f)
      if k=='cut': os.truncate(f,R.randrange(n) if n else 0)
      elif k=='zero': os.truncate(f,0)
      elif k=='long': open(f,'ab').write(b'xx')
      elif k=='del': os.remove(f)
      else: open(os.path.dirname(f)+'/._'+os.path.basename(f),'wb').write(b'apple')
      stat['t_'+k]+=1
    except FileNotFoundError: pass
ws=[W(n) for n in 'abc']
hurt=set()
def hurt_local():
  n=R.choice('abc'); fs=[f for f in glob.glob(base+'/'+n+'/**/*.wav',recursive=True)]
  if fs:
    f=R.choice(fs); os.truncate(f,os.path.getsize(f)//2); hurt.add((n,f)); stat['t_local']+=1
def partial():
  return glob.glob(media+'/*/.partial*')+glob.glob(base+'/[abc]/**/.partial*',recursive=True)
for i in range(rounds):
  w=R.choice(ws); w.ev.clear(); w.ev.wait(20); time.sleep(R.random()**2*0.25)
  if R.random()<.7:
    seen0=set(partial()); t=time.time()
    if R.random()<.7: [tamper() for _ in range(3)]
    while time.time()-t<4:
      new=set(partial())-seen0
      if new: break
    else: new=None
    if new:
      stat['kill_with_partial']+=1
      if R.random()<.6:
        for o in ws:
          if o is not w: o.p.kill(); o.p.wait(); stat['kills']+=1; o.start()
  if R.random()<.1: hurt_local()
  if w.p.poll() is not None: stat['selfcrash']+=1; print(w.err); 
  w.p.kill(); w.p.wait(); stat['kills']+=1
  if R.random()<.5: tamper()
  w.start()
stat['partials_at_end']=len(files(True))-len(files())
for w in ws: w.p.kill(); w.p.wait()
for r in range(3):
  for n in 'abc': 
    p=run('sync',base,n); last=p.stdout.split('\n')[1]; 
    print('settle',r,n,last,p.stderr[-300:])
ids={}
for n in 'abc':
  c=collections.Counter()
  for l in run('dump',base,n).stdout.splitlines():
    x=l.split(' ')
    if x[0]=='R': ids.setdefault(x[1],{})[n]=x[2]; c[x[2]]+=1
    elif n=='a': stat['folder_'+x[2]]+=1; ids.setdefault(x[1],{}); 
    if x[0]=='F' and x[2]!='partial' : ids[x[1]]['folder']='sys' if '/._' in l else x[2]
  print(n,dict(c))
paths={}
for n in 'abc':
  for l in run('dump',base,n).stdout.splitlines():
    x=l.split(' ')
    if x[0]=='R': paths[(x[1],n)]=x[3]
H=lambda i,n:(n,paths.get((i,n))) in hurt
bad=[(i,v,[n for n in 'abc' if H(i,n)]) for i,v in ids.items() if any(v.get(n)!='good' and not H(i,n) for n in 'abc') or v.get('folder')=='bad']
print('hurt',len(hurt))
print('resources',len(ids),'not good everywhere',len(bad),bad[:10]); print(dict(stat)); print(dict(fails))
