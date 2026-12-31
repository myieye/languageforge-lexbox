while [ $(grep -c '"op":"phase:fwsync"' out/large-mid.jsonl) -lt 2 ]; do sleep 1; done
P=$(pgrep -f "^bash b3.sh"); kill $P $(pgrep -P $P); sleep 1; for p in $(pgrep -f "SpeedLab.dll $PWD/w-edit"); do kill $p; done
for v in new rel mid mid new rel; do timeout 200 node screen.mjs $v 1 >> out/screen-$v.jsonl; done; echo done $(date -u +%H:%M)
