#!/bin/bash
# app.sh A|B : the release build, A on 6140, B on 6141, each with its own data
. $(dirname $0)/env.sh; V=$TRYOUT_ROOT/worlds/hour/$1; case $1 in A) p=6140;; B) p=6141;; esac
[ -f $H/$1.pid ] && kill $(cat $H/$1.pid) 2>/dev/null && sleep 2
mkdir -p $V $H/auth $H/fw$1
export LAB_OFFLINE_FILE=$H/offline-$1 LAB_USER=$1 ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS=http://localhost:$p http_ports=$p FwLiteWeb__OpenBrowser=false FwLiteWeb__BaseDataDir=$V LcmCrdt__ProjectPath=$V FwDataBridge__ProjectsFolder=$H/fw$1 FwDataBridge__TemplatesFolder=$TRYOUT_ROOT/templates FwLiteWeb__EnableFileLogging=false FwLite__UpdateCheckCondition=Never BROWSER=/bin/true FwLite__OfferMergingInCrdtProjects=true Auth__CacheFileName=$H/auth/$1.json
cd $H/app; setsid nohup dotnet FwLiteWeb.dll >> $H/logs/$1.out 2>&1 & echo $! > $H/$1.pid
for i in $(seq 150); do curl -s -o /dev/null http://localhost:$p/health && exit 0; sleep .2; done; echo "$1 did not start"; tail -5 $H/logs/$1.out
