#!/bin/bash
# hs.sh <world> <new|old>: get changes, sync with the .fwdata (three times), send
. $(dirname $0)/env.sh; W=$T/T/worlds/$1; export TRYOUT_FW=$W/fw; f=$W/fw/lab/lab.fwdata; cp $f $W/before.fwdata
if [ ${2:-new} = old ]; then ot http $W/srv lab $URL; ot sync $W/srv lab lab; ot sync $W/srv lab lab; ot http $W/srv lab $URL
else nt http $W/srv lab $URL; nt world $1 sync; nt http $W/srv lab $URL; fi 2>&1 | grep -v '^   at' | cut -c1-400 | tail -12
python3 $T/fwdiff.py $W/before.fwdata $f > $W/fwdiff.txt; python3 $T/integrity.py $f | grep -v 'unused msa'
