import an,sys,re
A=an.rd(sys.argv[1].split(',')); B=an.rd(sys.argv[2].split(','))
def f(d,c): return {x for x in d.get(c,()) if not x.startswith(('ORDER of M','PLACE'))}
n=0
for c in sorted(set(A)|set(B)):
    a,b=f(A,c),f(B,c)
    if a!=b: n+=1; print(c,'| only new',sorted(x[:90] for x in a-b)[:3],'| only old',sorted(x[:90] for x in b-a)[:3])
print('pairs',len(A),len(B),'differ',n)
