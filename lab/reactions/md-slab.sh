#!/bin/bash
# md-slab.sh old|new from groups size histories
set -u
v=$1; for i in $(seq 0 $(($3-1))); do
 MERGE_SYNC_HISTORIES=$5 LAB_FROM=$(($2+i*$4)) LAB_COUNT=$4 LAB_OUT=/tmp/run/md-slab-$v.txt /tmp/run/dn vstest /home/user/wt/md-sbin-$v/FwLiteProjectSync.Tests.dll --TestCaseFilter:"FullyQualifiedName~RandomMergeSyncTests.Lab" >> /tmp/run/md-slab-$v.log 2>&1
done; echo finished >> /tmp/run/md-slab-$v.txt
