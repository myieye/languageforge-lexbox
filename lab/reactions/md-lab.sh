#!/bin/bash
# md-lab.sh old|new from groups size : random merges in small processes, on copied binaries
set -u
v=$1; for i in $(seq 0 $(($3-1))); do
 LAB_FROM=$(($2+i*$4)) LAB_COUNT=$4 LAB_OUT=/tmp/run/md-lab-$v.txt /tmp/run/dn vstest /home/user/wt/md-bin-$v/LcmCrdt.Tests.dll --TestCaseFilter:"FullyQualifiedName~RandomMergeTests.Lab" >> /tmp/run/md-lab-$v.log 2>&1
done; echo finished >> /tmp/run/md-lab-$v.txt
