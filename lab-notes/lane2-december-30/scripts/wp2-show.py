import sys,re
log,name=sys.argv[1:3]
s=open(log).read()
s='\n'.join(l for l in s.split('\n') if not l.startswith('[xUnit'))
i=s.find('.'+name)
while i>=0:
    j=s.find('Standard Output Messages',i); 
    k=re.search(r'\n  (Passed|Failed) ',s[j:]); e=j+(k.start() if k else 20000)
    ls=s[j:e].split('\n')
    print('\n'.join(l[:int(sys.argv[3]) if len(sys.argv)>3 else 230] for l in ls)); break
