#!/bin/bash
# hs.sh <world>: get changes, sync with the .fwdata twice, send, and list what changed in the file
. $(dirname $0)/env.sh; W=$T/T/worlds/$1; export TRYOUT_FW=$W/fw; f=$W/fw/lab/lab.fwdata; cp $f $W/before.fwdata
t(){ s=$(date +%s.%N); "$@" 2>&1 | grep -v '^   at' | cut -c1-400 | tail -12; echo "   $(python3 -c "import time;print(round(time.time()-$s,1))") s: ${*:2:1} ${*:4:1}"; }
t nt http $W/srv lab $URL; t nt sync $W/srv lab lab; t nt sync $W/srv lab lab; t nt http $W/srv lab $URL
python3 $T/fwdiff.py $W/before.fwdata $f > $W/fwdiff.txt; cut -c1-28 $W/fwdiff.txt | grep -E '^(GONE|NEW|CHG)' | awk '{print $1,$2}' | sort | uniq -c; python3 $T/integrity.py $f | grep -v 'unused msa'
