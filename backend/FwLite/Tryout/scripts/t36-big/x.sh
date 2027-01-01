#!/bin/bash
# x.sh A B ...: each device syncs with the server, in that order
. $(dirname $0)/env.sh; for d in "$@"; do case $d in A) p=5740;; B) p=5741;; C) p=5742;; esac; echo "$d $(curl -s -m 100 -X POST "http://localhost:$p/api/test/lab/lab-http?url=$URL"|cut -c1-300)"; done
