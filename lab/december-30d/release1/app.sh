#!/bin/bash
# app.sh <port> <old|new|dec|comb> <projects dir>: the real app on that folder; writes its pid
. $(dirname $0)/env.sh; p=$1; v=$2; d=$3
export LAB_USER=U$p ASPNETCORE_ENVIRONMENT=${ENVN:-Development} ASPNETCORE_URLS=http://localhost:$p FwLite__DevAssetsPort=${VITE:-1} FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$d FwDataBridge__ProjectsFolder=$S/T/nofw FwLiteWeb__LogFileName=$S/logs/app$p.txt Auth__CacheFileName=$S/auth/$p.json FwDataBridge__TemplatesFolder=$S/T/templates
mkdir -p $S/T/nofw; cd /home/user/wt/r1-$v/backend/FwLite/FwLiteWeb
setsid nohup dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > $S/logs/app$p.out 2>&1 & echo $! > $S/app$p.pid
for i in $(seq 200); do curl -s -o /dev/null http://localhost:$p/ && exit 0; sleep .1; done; echo "$p did not start"; tail -5 $S/logs/app$p.out
