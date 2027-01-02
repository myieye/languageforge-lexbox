#!/bin/bash
# app.sh <device> <new|old> <world>   A 5950, B 5960
. $(dirname $0)/env.sh; W=$T/worlds/${3:-up}; V=${4:-$1}; case $1 in A) p=5950;; B) p=5960;; C) p=5955;; D) p=5965;; esac
[ $2 = old ] && { R=$O; v=5971; } || { R=$N; v=5970; }
export LAB_USER=$1 ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$p FwLite__DevAssetsPort=$v FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$W/$V FwDataBridge__ProjectsFolder=$W/fwcopy$V FwLiteWeb__LogFileName=$T/logs/$1.txt Auth__CacheFileName=$T/auth/$1.json FwLite__OfferMergingInCrdtProjects=true
mkdir -p $W/fwcopy$V $W/$V; cd $R/FwLiteWeb
setsid nohup dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > $T/logs/$1.out 2>&1 & echo $! > $T/$1.pid
for i in $(seq 90); do curl -s -o /dev/null http://localhost:$p/api/mini-lcm/Harmony/lab/entries?count=1 && exit 0; sleep .5; done; echo "$1 did not start"; tail -5 $T/logs/$1.out
