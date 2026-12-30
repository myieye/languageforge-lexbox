#!/bin/bash
# app.sh <device> <world>
. $(dirname $0)/env.sh; W=$T/worlds/$2; case $1 in A) p=6050;; B) p=6060;; C) p=6055;; esac
export LAB_USER=$1 ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$p FwLite__DevAssetsPort=6070 FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$W/$1 FwDataBridge__ProjectsFolder=$W/fwcopy$1 FwLiteWeb__LogFileName=$T/logs/$1.txt Auth__CacheFileName=$T/auth/$1.json FwLite__OfferMergingInCrdtProjects=true
mkdir -p $W/fwcopy$1; cd $N/FwLiteWeb
setsid nohup dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > $T/logs/$1.out 2>&1 & echo $! > $T/$1.pid
for i in $(seq 90); do curl -s -o /dev/null http://localhost:$p/api/mini-lcm/Harmony/lab/entries?count=1 && exit 0; sleep .5; done; echo "$1 did not start"; tail -5 $T/logs/$1.out
