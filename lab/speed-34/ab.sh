#!/bin/bash
# ab.sh <rounds> <tag> <phases>: dev/new take turns, each on a fresh copy
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TEMPLATES=/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates
cd /tmp/run/r34; mkdir -p out; n=$1; tag=$2; shift 2
for r in $(seq $n); do o="dev new"; [ $((r%2)) = 0 ] && o="new dev"; for b in $o; do src=base; [ $b = new ] && src=base-new
 w=w-$tag-$b; rm -rf $w; mkdir $w; cp $src/crdt.sqlite base/remote-*.json $w/; [ "$FW" ] && cp -r $src/fw $src/fw_snapshot.json $w/
 (cd lab-$b; dotnet SpeedLab.dll /tmp/run/r34/$w "$@") 2>&1 | sed -u "s/^{/{\"load\":$(cut -d' ' -f1 /proc/loadavg),\"round\":$r,/" >> out/$tag-$b.jsonl; rm -rf $w; done; done; echo done $tag
