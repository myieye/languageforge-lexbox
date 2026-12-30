#!/bin/bash
cd /tmp/run/obn; s() { curl -sf localhost:$2/api/healthz -o /dev/null -m 3 || curl -s localhost:$2/api/crdt/checkConnection -o /dev/null -m 3 || (nohup setsid ./server.sh $1 $2 $3 >/dev/null 2>&1 &); }
s rel 5601 lexbox_rel; s new 5602 lexbox_new; s new 5603 lexbox_new2
s new 5604 lexbox_new3
