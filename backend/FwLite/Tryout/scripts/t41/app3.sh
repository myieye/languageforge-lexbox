#!/bin/bash
# app3.sh E|F|D : apps beside the run, built with wifi-on-linux.patch. E 6143 and F 6144: copies of both devices, D 6145: the FieldWorks project itself
. $(dirname $0)/env.sh; V=$H/x/$1; case $1 in E) p=6143;; F) p=6144;; D) p=6145;; esac
[ -f $H/$1.pid ] && kill $(cat $H/$1.pid) 2>/dev/null && sleep 2; mkdir -p $V/fw $V/crdt
export LAB_WIFI=1 ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS=http://localhost:$p http_ports=$p FwLiteWeb__OpenBrowser=false FwLiteWeb__BaseDataDir=$V/crdt LcmCrdt__ProjectPath=$V/crdt FwDataBridge__ProjectsFolder=$V/fw FwDataBridge__TemplatesFolder=$TRYOUT_ROOT/templates FwLiteWeb__EnableFileLogging=false FwLite__UpdateCheckCondition=Never BROWSER=/bin/true FwLite__OfferMergingInCrdtProjects=true Auth__CacheFileName=$H/auth/$1.json; unset LAB_MEDIA_URL
cd $H/app3; setsid nohup dotnet FwLiteWeb.dll >> $H/logs/$1.out 2>&1 & echo $! > $H/$1.pid
for i in $(seq 200); do curl -s -o /dev/null http://localhost:$p/health && exit 0; sleep .2; done; echo "$1 did not start"; tail -5 $H/logs/$1.out
