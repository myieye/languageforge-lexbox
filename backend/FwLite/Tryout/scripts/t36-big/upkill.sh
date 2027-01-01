#!/bin/bash
# kill the app while it brings develop's project up to date, then compare with a device that did it in one go
cd $(dirname $0); . ./env.sh; rm -rf T/worlds/big/C; cp -r T/worlds/keep/A-old2 T/worlds/big/C
for s in 4 9 14 20 27; do ./app.sh C new T/worlds/big/C; (curl -s -m 100 "http://localhost:5742/api/mini-lcm/Harmony/lab/entries?count=1" >/dev/null &) ; sleep $s; kill -9 $(cat C.pid); ls -la T/worlds/big/C/projects | awk 'NR>3{printf "%s %s  ",$9,$5}'; echo " killed after $s s"; done
./app.sh C new T/worlds/big/C; time curl -s -m 200 "http://localhost:5742/api/mini-lcm/Harmony/lab/entries?count=1" | head -c 100; echo; python3 cmp.py T/worlds/big/A T/worlds/big/C; kill $(cat C.pid)
