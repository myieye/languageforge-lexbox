#!/bin/bash
# app.sh <A|B|C|D> <new|old> [data dir]: A 5970, B 5971, C 5972, D 5973; vite new 5975, old 5976
. $(dirname $0)/env.sh; V=$T/${3:-$1}; case $1 in A) p=5970;; B) p=5971;; C) p=5972;; D) p=5973;; esac
[ $2 = old ] && { R=$O; v=5976; } || { R=$N; v=5975; }
[ -f $T/$1.pid ] && kill $(cat $T/$1.pid) 2>/dev/null && sleep 2
export LAB_SERVER=http://127.0.0.1:5978 LAB_OFFLINE_FILE=$T/offline-$1 LAB_USER=$1 ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$p FwLite__DevAssetsPort=$v FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$V/projects FwDataBridge__ProjectsFolder=$V/fw FwLiteWeb__LogFileName=$T/logs/$1.txt Auth__CacheFileName=$T/auth/$1.json
export FwDataBridge__TemplatesFolder=$T/T/templates
mkdir -p $V/fw $V/projects; cd $R/FwLiteWeb
setsid nohup dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > $T/logs/$1.out 2>&1 & echo $! > $T/$1.pid
for i in $(seq 90); do curl -s -o /dev/null http://localhost:$p/ && exit 0; sleep .5; done; echo "$1 did not start"; tail -5 $T/logs/$1.out
