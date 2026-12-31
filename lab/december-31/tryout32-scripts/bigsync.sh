#!/bin/bash
cd $(dirname $0); . ./env.sh; W=T/worlds/big; export TRYOUT_VERN=ar,sw,hi,am TRYOUT_FW=$T/$W/fw
t(){ s=$(date +%s.%N); "$@" 2>&1 | tail -2 | cut -c1-300; echo "   $(python3 -c "import time;print(round(time.time()-$s,1))") s: ${*:2:1}"; }
[ -n "$1" ] && nt world big fw all $1; t nt http $W/srv lab $URL;t nt sync $W/srv lab lab;t nt sync $W/srv lab lab;t nt http $W/srv lab $URL
