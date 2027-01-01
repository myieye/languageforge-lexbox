#!/bin/bash
# app.sh <A|B|C|D> <new|old> [data dir]: A 5740, B 5741, C 5742, D 5743; vite new 5745, old 5746
. $(dirname $0)/env.sh; V=$T/${3:-$1}; case $1 in A) p=5740;; B) p=5741;; C) p=5742;; D) p=5743;; esac
[ $2 = old ] && { R=$O; v=5746; } || { R=$N; v=5745; }
[ -f $T/$1.pid ] && kill $(cat $T/$1.pid) 2>/dev/null && sleep 2
export LAB_OFFLINE_FILE=$T/offline-$1 LAB_USER=$1 ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$p FwLite__DevAssetsPort=$v FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$V/projects FwDataBridge__ProjectsFolder=$V/fw FwLiteWeb__LogFileName=$T/logs/$1.txt Auth__CacheFileName=$T/auth/$1.json
export FwDataBridge__TemplatesFolder=$T/T/templates
mkdir -p $V/fw $V/projects; cd $R/FwLiteWeb
setsid nohup dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > $T/logs/$1.out 2>&1 & echo $! > $T/$1.pid
for i in $(seq 90); do curl -s -o /dev/null http://localhost:$p/ && exit 0; sleep .5; done; echo "$1 did not start"; tail -5 $T/logs/$1.out
