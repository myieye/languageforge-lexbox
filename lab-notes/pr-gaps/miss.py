import subprocess,sys,re
R='/home/user/languageforge-lexbox'
g=lambda *a:subprocess.run(['git','-C',R,*a],capture_output=True).stdout.decode('utf8','replace')
h,rev=sys.argv[1:3];cur=None;c={}
last=lambda r,f:c.setdefault((r,f),set(x.strip() for x in g('show',r+':'+f).split('\n')))
for l in g('show','--format=','-U0',h).split('\n'):
    if l.startswith('+++ '): cur=l[6:]
    elif l.startswith('+') and cur and len(l.strip())>22 and not re.search('\.po$|verified',cur):
        s=l[1:].strip()
        if s in last('origin/claude/lab-batch25',cur) and s not in last(rev,cur): print(cur.split('/')[-1],'|',s[:170])
