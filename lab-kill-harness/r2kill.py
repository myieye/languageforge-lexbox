import os,sys,shutil,subprocess,random,time,signal,hashlib,tempfile,json
S='/tmp/claude-0/-home-user/ace26d35-145a-5ae7-83d6-1f7c3967a5bf/scratchpad'
B=S+'/r2drv/bin/Debug/net11.0'; HG=B+'/Mercurial/hg'
SRC='/tmp/interrupted-send-receive-test-M1InpU'
env=dict(os.environ,DOTNET_ROOT='/root/.dotnet',PATH='/root/.dotnet:'+os.environ['PATH'],TZ='Europe/Vienna',HGENCODING='UTF-8',ChorusRequirePlugins='1',HGDEMANDIMPORT='disable')
def hg(d,*a,ok=True):
    r=subprocess.run([HG,'-R',d,*a],cwd=d,env=env,capture_output=True,text=True)
    if ok and r.returncode: raise Exception(f'hg {a}: {r.stderr}')
    return r.stdout
class Proj:
    def __init__(s,root,seed):
        s.root=root; s.r=random.Random(seed)
        shutil.copytree(SRC+'/headless',root+'/headless'); os.makedirs(root+'/hubs'); shutil.copytree(SRC+'/hub',root+'/hubs/hub')
        s.fw=root+'/headless/fw'; s.fd=s.fw+'/fw.fwdata'; s.hub=root+'/hubs/hub'
        open(root+'/w.conf','w').write(f"[paths]\n/ = {root}/hubs/*\n[web]\npush_ssl=false\nallow_push=*\nrefreshinterval=0\n")
        s.srv=subprocess.Popen([HG,'serve','--web-conf',root+'/w.conf','--address','127.0.0.1','--port','0','--print-url'],env=env,stdout=subprocess.PIPE,text=True)
        s.url=s.srv.stdout.readline().strip().rstrip('/')+'/'
        s.url='http://127.0.0.1:'+s.url.rstrip('/').split(':')[-1]+'/'
        s.pics={}
    def close(s): s.srv.kill(); s.srv.wait()
    def drv(s,cmd,arg=None,kill=None,log=None):
        p=subprocess.Popen(['dotnet',B+'/r2drv.dll',cmd,s.root+'/headless',arg or s.url],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,start_new_session=True)
        killed=False
        if kill:
            import threading
            def k():
                nonlocal killed
                try: os.killpg(p.pid,signal.SIGKILL); killed=True
                except ProcessLookupError: pass
            if 'after' in kill:
                out=''
                for l in p.stdout:
                    out+=l
                    if kill['after'] in l: time.sleep(kill['ms']/1000); k(); break
                out+=p.stdout.read()
                p.wait()
            elif 'on' in kill:
                size=os.path.getsize(s.fd)
                stop=threading.Event(); nth=[0]
                def w():
                    was=False
                    while not stop.is_set():
                        if kill['on']=='updatestate': now=os.path.exists(s.fw+'/.hg/updatestate')
                        else:
                            try: now=os.path.getsize(s.fd)<size-20000
                            except OSError: now=False
                        if now and not was:
                            nth[0]+=1
                            if nth[0]==kill['nth']: time.sleep(kill['ms']/1000); k(); return
                        was=now; time.sleep(.0003)
                th=threading.Thread(target=w); th.start(); out=p.communicate()[0]; stop.set(); th.join()
            else:
                t=threading.Timer(kill['ms']/1000,k); t.start(); out=p.communicate()[0]; t.cancel()
        else: out=p.communicate()[0]
        return p.returncode,out
    def theirs(s,gloss=True,pics=0,size=300000):
        hg(s.hub,'update','--clean','tip')
        if gloss:
            f=[os.path.join(d,n) for d,_,ns in os.walk(s.hub) for n in ns if n.endswith('.lexdb') and 'theirs, old' in open(os.path.join(d,n)).read()]
            t=open(f[0]).read(); open(f[0],'w').write(t.replace('theirs, old','theirs, new'))
        for i in range(pics):
            p=f'LinkedFiles/Pictures/t{i}.png'; os.makedirs(s.hub+'/LinkedFiles/Pictures',exist_ok=True)
            b=s.r.randbytes(size); open(s.hub+'/'+p,'wb').write(b); s.pics[p]=hashlib.sha1(b).hexdigest()
        hg(s.hub,'commit','-A','-u','fieldworks','-m','theirs')
        hg(s.hub,'update','null')
    def ours(s):
        t=open(s.fd).read(); assert 'ours, old' in t; open(s.fd,'w').write(t.replace('ours, old','ours, new'))
    def has(s,x): return os.path.exists(s.fd) and x in open(s.fd,errors='replace').read()
    def hubfiles(s):
        o=s.root+'/out'; shutil.rmtree(o,ignore_errors=True); hg(s.hub,'archive','-r','tip',o); return o
