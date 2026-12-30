import json,sys
for f in sys.argv[1:]:
    print(f.split('/')[-1])
    for l in open(f):
        r=json.loads(l)
        def t(calls,n,k,idx=0,flt=''):
            x=[c[0] for c in calls if c[1].endswith(n) and c[2]==k and (k=='ret' or flt in str(c[3]))]; return x[idx] if len(x)>idx else None
        c=r['cold']['calls']; o=r['cold']['openCalls']; w=r['warm']['calls']
        print(r['load'],'cold open',t(c,'.OpenCrdtProject','call') or t(c,'.OpenFwDataProject','call'),t(c,'.OpenCrdtProject','ret') or t(c,'.OpenFwDataProject','ret'),'entries',t(c,'.GetEntries','call'),t(c,'.GetEntries','ret'),'words',r['cold']['words'],'| word: get',t(o,'.GetEntry','call'),t(o,'.GetEntry','ret'),'shown',r['cold']['open'],'| warm open',t(w,'.OpenCrdtProject','call'),t(w,'.OpenCrdtProject','ret'),'entries',t(w,'.GetEntries','call'),t(w,'.GetEntries','ret'),'restored',r['warm'].get('restored'),'words',r['warm']['words'])
