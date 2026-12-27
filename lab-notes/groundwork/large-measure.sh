#!/bin/bash
# large-measure.sh <app|dev|new|harmony|both>, run from anywhere: the measurements in README.md. env S: a folder with large/base and large/base-lexbox,
# which are copies of the projects and lexbox folders that "large.sh old" left after "make sync history sync edits:5 fwedits", plus a copy of the
# project with the id ...a2 (also in its ProjectData)
P=$S/large/big; L=$(cd "$(dirname "$0")" && pwd); export PORT=5099 TAIL=0
restore() { kill $(cat $S/large/lexbox-big.pid) 2>/dev/null; sleep .5; rm -rf $P/projects $P/lexbox; cp -a $S/large/base $P/projects; cp -a $S/large/base-lexbox $P/lexbox; sync; python3 $L/lexbox.py 5099 $P/lexbox > $S/large/lexbox-big.log 2>&1 & echo $! > $S/large/lexbox-big.pid; sleep 1; echo "-- $1" >> $P/log.txt; }
run() { bash $L/large.sh "$@"; }
export A=00000000-0000-0000-0000-0000000000a1 B=00000000-0000-0000-0000-0000000000a2
case $1 in
 app) restore "app, develop"; run old $P open; restore "app, rehearsal"; run new $P open; run new $P open; run new $P counts;;
 dev) export GC=1 LIMIT=2400; restore "FwHeadless, develop"; run old $P sync; run old $P "edits:6"; run old $P sync;;
 new) export GC=1 LIMIT=2400; restore "FwHeadless, rehearsal"; run new $P sync; run new $P "edits:6"; run new $P sync;;
 harmony) export GC=1 LIMIT=2400; restore "FwHeadless, rehearsal, daily sweep only"; run new $P harmony;;
 both) export GC=1 LIMIT=${LIMIT:-2400} PROJECTS="$A $B"; restore "two at once, limit $LIMIT, delay $DELAY, ${3:-rehearsal}"; run ${2:-new} $P both;;
esac
