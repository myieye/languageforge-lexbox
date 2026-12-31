#!/bin/bash
# a disk without any room at all
. $(dirname $0)/env.sh; W=$S/T/worlds/s29; M=$S/T/full; mkdir -p $M; mount -t tmpfs -o size=1g tmpfs $M; cp -r $W/A $M/p; mkdir -p $M/pad
python3 - $M <<'P'
import subprocess,sys,os
m=sys.argv[1]; subprocess.run(['mount','-o',f'remount,size={int(subprocess.check_output(["du","-sk",m]).split()[0])+300}k',m])
f=open(m+'/pad/x','wb')
try:
    while True: f.write(b'0'*4096); f.flush()
except OSError: pass
P
df -k $M | tail -1; VITE=5998 $S/app.sh 5995 new $M/p; timeout 120 node $S/ui.mjs 5995 $S/full0 | cut -c1-600; grep -ohE "disk I/O error|database or disk is full|No space left|Failed to (reconcile|migrate)[a-z ]*" $S/logs/app5995.out | sort | uniq -c
rm $M/pad/x; mount -o remount,size=1g $M; echo "-- with room, no restart"; timeout 120 node $S/ui.mjs 5995 $S/full0b | cut -c1-300; kill $(cat $S/app5995.pid); sleep 3; $S/app.sh 5995 new $M/p; curl -s -m 60 localhost:5995/api/mini-lcm/Harmony/lab/entries/count; kill $(cat $S/app5995.pid); sleep 3; python3 $S/raw.py $W/A/lab.sqlite $M/p/lab.sqlite; umount $M
