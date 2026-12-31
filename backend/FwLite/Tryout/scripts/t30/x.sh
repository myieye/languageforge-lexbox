#!/bin/bash
# x.sh A B ...: each device syncs with the server, in that order
. $(dirname $0)/env.sh; for d in "$@"; do case $d in A) p=5940;; B) p=5941;; C) p=5942;; esac; echo "$d $(curl -s -m 100 -X POST "http://localhost:$p/api/test/lab/lab-http?url=$URL"|cut -c1-300)"; done
