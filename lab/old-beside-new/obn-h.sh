#!/bin/bash
# copy the harness into a worktree and build it: obn-h.sh <rel|old|mid|new>
D=/home/user/wt/obn-$1/backend/FwLite/OldBesideNew; mkdir -p $D; cp /tmp/run/obn/src/*.cs* $D/
/tmp/run/obn-build.sh $1 FwLite/OldBesideNew/OldBesideNew.csproj -p:ObnVersion=$1; grep -E "error|exit" /tmp/run/obn-build-$1.log | sort -u | sed 's/\[.*//' | head -20; tail -1 /tmp/run/obn-build.txt
