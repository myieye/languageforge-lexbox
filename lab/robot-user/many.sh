#!/bin/bash
# many.sh <dir> <port> <list>: takes "<seed> <profile> <actions>" lines from the list until it is empty; each history has a backend and data of its own.
# EXTRA=--crowd also lets programs use the HTTP API all the time (crowd.mjs).
# Start it several times with other ports and the same list. Output in <dir>/many-<port>.log.
here=$(cd "$(dirname "$0")" && pwd); dir=$1; port=$2; list=$3
while :; do
  line=$(flock "$list.lock" bash -c 'head -1 "$1"; sed -i 1d "$1"' _ "$list"); [ -z "$line" ] && break
  set -- $line; timeout 600 node "$here/run.mjs" "$1" 1 --profile "$2" --actions "$3" --dir "$dir" --port "$port" ${EXTRA:-} 2>&1 | grep '^seed\|Error\|stopped by itself' >> "$dir/many-$port.log" || echo "seed $1 gave nothing" >> "$dir/many-$port.log"
done
echo done >> "$dir/many-$port.log"
