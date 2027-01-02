#!/bin/bash
. $(dirname $0)/env.sh
for x in "new 5970 /home/user/wt/tryout25" "old 5971 /home/user/wt/tryout25old"; do set -- $x; cd $3/frontend/viewer
VR=$3/frontend/viewer VP=$2 setsid nohup node node_modules/vite/bin/vite.js --config $T/vite.config.mjs --port $2 --strictPort > $T/logs/vite-$1.out 2>&1 & echo $! > $T/vite-$1.pid; done
