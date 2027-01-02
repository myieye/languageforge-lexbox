#!/bin/bash
. $(dirname $0)/env.sh
for x in "new 5975 /home/user/wt/tryout" "old 5976 /home/user/wt/tryout-old"; do set -- $x; [ -d $3/frontend/viewer/node_modules ] || continue; [ -f $T/vite-$1.pid ] && kill -0 $(cat $T/vite-$1.pid) 2>/dev/null && continue; cd $3/frontend/viewer
VR=$3/frontend/viewer VP=$2 setsid nohup node node_modules/vite/bin/vite.js --config $T/vite.config.mjs --port $2 --strictPort > $T/logs/vite-$1.out 2>&1 & echo $! > $T/vite-$1.pid; done
