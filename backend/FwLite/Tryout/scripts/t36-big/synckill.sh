#!/bin/bash
# synckill.sh <device> <seconds...>: kill the app that long after a sync started
cd $(dirname $0); . ./env.sh; d=$1; shift; case $d in A) p=5740;; B) p=5741;; esac
for s in "$@"; do curl -s -m 60 "http://localhost:$p/api/mini-lcm/Harmony/lab/entries?count=1" >/dev/null; (curl -s -m 60 -X POST "http://localhost:$p/api/test/lab/lab-http?url=$URL" >> logs/synckill.out 2>&1; echo " [$s]" >> logs/synckill.out) & sleep $s; kill -9 $(cat $d.pid); wait; python3 - $d <<'P'
import sqlite3,sys
c=sqlite3.connect(f'file:/tmp/bp/T/worlds/big/{sys.argv[1]}/projects/lab.sqlite?mode=ro',uri=True); print('commits',c.execute('select count(*) from Commits').fetchone()[0],c.execute('pragma quick_check').fetchone()[0])
P
./app.sh $d new T/worlds/big/$d; done; cat logs/synckill.out
