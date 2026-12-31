# an.py <outs,comma> -- <control outs> : findings that the control with two FieldWorks users doesn't have, grouped by their shape
import re,sys,glob,collections,os
O=os.path.dirname(os.path.abspath(__file__))+'/out/'
def norm(t):
    t=re.sub(r'\b\d{1,4}\b(?= (main|citation|other|component|variant|allomorph|reversal))','N',t)
    t=re.sub(r'\d+ new by',r'N new by',t)
    return t
def rd(names):
    d=collections.defaultdict(set)
    for n in names:
        for f in glob.glob(O+n+'/findings-*.tsv'):
            for l in open(f):
                a=l.rstrip('\n').split('\t'); d[a[1]].add(norm(a[2]))
    return d
if __name__=='__main__':
    i=sys.argv.index('--') if '--' in sys.argv else len(sys.argv)
    A=rd(sys.argv[1:i]); B=rd(sys.argv[i+1:])
    print('pairs with a finding',len(A),'control',len(B),'findings',sum(map(len,A.values())),'also in control',sum(len(A[c]&B[c]) for c in A),'pairs all same',sum(A[c]<=B[c] for c in A))
    if '(all)' in A: print('ALL:',A['(all)'])
    g=collections.defaultdict(list)
    for c in A:
        new=A[c]-B[c]
        if not new: continue
        k=set()
        for f in new:
            w=f.split(' '); 
            k.add(w[0]+' '+('' if w[0] in('ORDER',) else re.sub(r'\.(domain|type|publication)\..*',r'.\1',w[1] if len(w)>1 else '')))
        g[' + '.join(sorted(k))[:150]].append((c,sorted(new)))
    for k,v in sorted(g.items(),key=lambda t:-len(t[1])):
        print(len(v),k)
        for c,n in v[:3]: print('     ',c,'|',n[0][:230])
