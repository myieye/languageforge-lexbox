cd /tmp/run/r34; rm -f out/screen-*.jsonl
for r in 0 1 2; do o="dev new"; [ $r = 1 ] && o="new dev"; for k in crdt fw; do for b in $o; do timeout 240 node screen2.mjs $b 1 $k $r; done; done; done; echo end
