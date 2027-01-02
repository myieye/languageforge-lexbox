#!/bin/bash
cd $(dirname $0); . ./env.sh; [ -f repl.pid ] && kill -9 $(cat repl.pid) 2>/dev/null; sleep .5
setsid nohup node repl.mjs > logs/repl.out 2>&1 & echo $! > repl.pid; sleep 1
