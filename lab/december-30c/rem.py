import sys,re,collections
c=collections.defaultdict(list);n=0
for f in sys.argv[1:]:
  for l in open(f):
    if l[0]=='#':continue
    a=l.rstrip('\n').split('\t'); n+=1
    fl=[x for x in a[1].split() if x.startswith('LOST')]
    if not fl: continue
    F,A,B=re.match(r'F\[(.*?)\] A\[(.*?)\] B.\[(.*)\]',a[0]).groups()
    lite=(A+' '+B).split()
    k=' '.join(x for x in fl)
    ld=any(o[0]=='d' for o in lite)
    c[(k,'litedel' if ld else 'nolitedel')].append((a[0],a[2]))
for k,v in sorted(c.items(),key=lambda t:-len(t[1])):
  print(len(v),k); 
  if k[1]=='nolitedel':
    for x in sorted(v,key=lambda x:len(x[0]))[:9]: print('    ',x)
