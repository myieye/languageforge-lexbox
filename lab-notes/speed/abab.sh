#!/bin/bash
# abab.sh <rounds> <tag> <phases...>: dev, ours, dev, ours ... each on a fresh copy of base (dev) or base-ours (ours); one JSON line per result in out/<tag>-<build>.jsonl
S=$SPEED_PARENT; cd $S/speed; mkdir -p out
n=$1; tag=$2; shift 2
for r in $(seq $n); do for b in ${BUILDS:-dev ours}; do
 src=base; [ $b != dev ] && src=${OURSBASE:-base-ours}
 w=w-$tag-$b; rm -rf $w; mkdir $w; cp $src/crdt.sqlite $src/remote-*.json $w/; [ -n "$FW" ] && cp -r $src/fw $src/fw_snapshot.json $w/
 $S/lock.sh ./run.sh ${b%-*} $PWD/$w "$@" 2>&1 | sed -u "s/^{/{\"load\":$(cut -d' ' -f1 /proc/loadavg),\"round\":$r,/" >> out/$tag-$b.jsonl
 rm -rf $w
done; done
