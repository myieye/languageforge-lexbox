#!/bin/bash
# turns.sh <rounds> <tag> <phases...>: develop, batch 27, batch 29 in a turning order, each on a fresh copy; FW=1 takes the FieldWorks project along
cd /tmp/run/speed29; mkdir -p out; n=$1; tag=$2; shift 2; o=(rel mid new)
for r in $(seq $n); do for k in 0 1 2; do b=${o[$(( (r + k * (r % 2 ? 1 : 2)) % 3 ))]}
 src=base; [ $b != rel ] && src=base-$b; [ -n "$FW" ] && src=base-${b}fw
 w=w-$tag-$b; rm -rf $w; mkdir $w; cp $src/crdt.sqlite base/remote-*.json $w/; [ -n "$FW" ] && cp -r $src/fw $src/fw_snapshot.json $w/
 flock /tmp/run/speed29/lock ./run.sh $b $PWD/$w "$@" 2>&1 | sed -u "s/^{/{\"load\":$(cut -d' ' -f1 /proc/loadavg),\"round\":$r,/" >> out/$tag-$b.jsonl
 rm -rf $w
done; done
