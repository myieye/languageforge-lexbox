#!/bin/bash
cd $(dirname $0); . ./env.sh; W=T/worlds/big; export TRYOUT_VERN=ar,sw,hi,am TRYOUT_FW=$T/$W/fw
t(){ s=$(date +%s.%N); "$@" 2>&1 | tail -2 | cut -c1-300; echo "   $(python3 -c "import time;print(round(time.time()-$s,1))") s: ${*:2:1}"; }
t nt http $W/srv/projects lab $URL; rm -rf $W/A $W/B; mkdir -p $W/A $W/B; t nt join $W/A/projects $W/srv/projects lab; t nt http $W/A/projects lab $URL; export JOIN_ROLE=Editor; t nt join $W/B/projects $W/srv/projects lab; t nt http $W/B/projects lab $URL
