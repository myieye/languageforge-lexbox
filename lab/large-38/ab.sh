# ab.sh <rounds> <tag> <phases...>
. /tmp/run/large38/env.sh
export TEMPLATES=$(ls -d /root/.nuget/packages/sil.lcmodel/*/contentFiles/Templates | tail -1)
n=$1; tag=$2; shift 2
for r in $(seq $n); do o="before after"; [ $((r%2)) = 0 ] && o="after before"; for b in $o; do
 w=$L/w-$tag-$b; rm -rf $w; mkdir $w; cp $L/base/crdt.sqlite $L/base/remote-*.json $w/; [ "$PREP" ] && python3 $L/$PREP $w/crdt.sqlite $b
 [ "$FW" ] && cp -r $L/base/fw $L/base/fw_snapshot.json $w/
 (cd $L/lab-$b; nice -n -15 dotnet SpeedLab.dll $w "$@") 2>&1 | sed -u "s/^{/{\"load\":$(cut -d' ' -f1 /proc/loadavg),\"round\":$r,/" >> $L/$tag-$b.jsonl; rm -rf $w; done; done; echo done $tag
