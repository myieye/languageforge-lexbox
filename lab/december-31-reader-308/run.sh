#!/bin/bash
# run.sh mode timing variant kinds ops seed count   (own copy of the output folder, because runs share a project folder)
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
export R308_MODE=$1 R308_TIMING=$2 R308_VARIANT=$3 R308_KINDS=$4 R308_OPS=$5 R308_SEED=$6 R308_COUNT=$7
export R308_OUT=/tmp/run/r308/$1-$2-$3-$4-$5-$6-$7.tsv
b=base; [ $1 = new ] && b=new
d=/tmp/run/r308/w-$1; [ -d $d ] || cp -r /tmp/run/r308/bin-$b $d; cd $d
/tmp/run/slot.sh dotnet vstest FwLiteProjectSync.Tests.dll --TestCaseFilter:"FullyQualifiedName~Scratch308Tests" 2>&1 | grep -E "Passed!|Failed|rror|Exception|   at FwLite" | head -12
