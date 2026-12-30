#!/bin/bash
. $(dirname $0)/env.sh; cd /home/user/wt/tryout27/frontend/viewer
cp $T/vite.config.mjs ./vite.t27.config.mjs
setsid nohup node node_modules/vite/bin/vite.js --config ./vite.t27.config.mjs --port 6070 --strictPort > $T/logs/vite.out 2>&1 & echo $! > $T/vite.pid
