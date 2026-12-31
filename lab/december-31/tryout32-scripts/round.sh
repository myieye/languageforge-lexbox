#!/bin/bash
# round.sh <world> : FieldWorks sync, both devices, all compared
cd $(dirname $0); . ./env.sh; ./hs.sh $1; for i in 1 2; do for q in 5970 5971; do curl -s -X POST "http://localhost:$q/api/test/lab/lab-http?url=$URL";echo; done; done; ./hs.sh $1 | grep sync; ./check.sh $1; cut -c1-${W:-300} T/worlds/$1/fwdiff.txt
