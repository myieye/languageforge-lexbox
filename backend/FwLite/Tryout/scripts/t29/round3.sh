#!/bin/bash
# round3.sh <world> <seed> <steps>
cd $(dirname $0); touch logs/soaking; (./hsloop.sh $1 > logs/hsloop.txt 2>&1; touch logs/loopdone) & rm -f logs/loopdone
PORT2=5971 timeout 420 node soak2.mjs $2 $3 5970 /project/lab 2>&1 | grep -v 'CONSOLE\|PAGEERR.*Cannot'; rm logs/soaking; while [ ! -f logs/loopdone ]; do sleep 1; done
cat logs/hsloop.txt | grep -v 'sync 0/0' | tr '\n' ' '; echo; for i in 1 2; do for q in 5970 5971; do curl -s -X POST "http://localhost:$q/api/test/lab/lab-http?url=http://127.0.0.1:5978"; done; done; ./hs.sh $1; for q in 5970 5971; do curl -s -X POST "http://localhost:$q/api/test/lab/lab-http?url=http://127.0.0.1:5978"; done; ./check.sh $1
python3 - $2 $1 <<'P'
import re,sys
t=open(f'T/worlds/{sys.argv[2]}/out/crdt.json').read(); f=open(f'T/worlds/{sys.argv[2]}/out/fw.json').read(); log=open(f'logs/soak-{sys.argv[1]}.txt').read()
z=set(re.findall(r'\bz\d+q',log)); print('texts',len(z),'not in server',sorted(x for x in z if x not in t),'not in fw',sorted(x for x in z if x not in f)); w=set(re.findall(r'fwz\d+',open('logs/hsloop.txt').read())); print('fw texts gone',sorted(x for x in w if x not in f))
P
