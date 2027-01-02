#!/bin/bash
# hs.sh <world> <new|old> : what the server's Sync does: get changes, sync with the .fwdata, send
. $(dirname $0)/env.sh; W=$T/worlds/$1; export TRYOUT_FW=$W/fw
if [ $2 = old ]; then ot http $W/srv lab $URL; ot sync $W/srv lab lab; ot sync $W/srv lab lab; ot http $W/srv lab $URL
else nt http $W/srv lab $URL; nt world $1 sync; nt http $W/srv lab $URL; fi
