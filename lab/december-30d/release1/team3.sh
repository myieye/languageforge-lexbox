#!/bin/bash
# team.sh <seed> <first|apps>: a team on develop's app and server is updated. first: server, then B, then A. apps: B, then A, then the server.
. $(dirname $0)/env.sh; seed=$1; order=$2; w=team$order$seed$OLDV; W=$S/T/worlds/$w; export TRYOUT_FW=$W/fw; pp=$((${PB:-5993}+$( [ $order = apps ] && echo 1 || echo 0))); URL=http://127.0.0.1:$pp; T=crdt$pp
PG="Host=127.0.0.1;Port=5999;Username=postgres;Database=$T"; rm -rf $W; mkdir -p $W/{srv,A,B}
export TLOG=$S/logs/t-$w.txt; : > $TLOG
psql -q -h 127.0.0.1 -p 5999 -U postgres -c "drop database if exists $T" -c "create database $T encoding 'UTF8' lc_collate 'C' lc_ctype 'C' template template0" 2>&1 | grep -v NOTICE
serve(){ [ -n "$SP" ] && kill $SP; dotnet /home/user/wt/r1-$1/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll serve $URL "$PG" > $W/serve.txt 2>&1 & SP=$!; sleep 3; }
O=${OLDV:-old}; srv=$O A=$O B=$O; serve $O; trap 'kill $SP' EXIT
t old seed29 lab >/dev/null; t $O sync $W/srv lab lab; t $O http $W/srv lab $URL
for d in A B; do t $O join $W/$d $W/srv lab >/dev/null; t $O http $W/$d lab $URL; done; t $O fill $W/A lab; t $O http $W/A lab $URL; t $O http $W/B lab $URL
check(){ # everybody has everything: each side read by its own version
 for d in srv B; do v=${!d}; python3 $S/raw2.py $W/A/lab.sqlite $W/$d/lab.sqlite "A($A) and $d($v)"; done
 t $srv replay $W/srv lab $W/replay; t $srv dump-crdt $W/replay lab $W/replay.json; t $srv dump-crdt $W/srv lab $W/crdt.json; t $srv dump-fw lab $W/fw.json; python3 $S/sidesall.py $W lab 2>&1 | grep -v "Headword: \| ORDER" | head -8
 python3 $S/raw2.py $W/srv/lab.sqlite $W/replay/lab.sqlite "server and its replay"; }
round(){ n=$1; echo "== $n: server $srv, A $A, B $B"
 t $A edits $W/A lab $((seed*100+n)) 25 "A${n}x"; t $B edits $W/B lab $((seed*100+n+50)) 25 "B${n}x"
 r=$((seed*7+n*3)); t $srv fwedit lab "#$((r%20))" gloss=fw${n}g note=fw${n}n; t $srv fwedit lab "#$(((r+5)%20))" rich movesense; t $srv fwedit lab "#$(((r+9)%20))" newentry=fw${n}new def=fw${n}d; t $srv fwedit lab "#$(((r+12)%20))" delex
 $( [ $((n%2)) = 1 ] && echo true || echo false) && { t $A http $W/A lab $URL; t $B http $W/B lab $URL; } || { t $B http $W/B lab $URL; t $A http $W/A lab $URL; }
 sy; for d in B A B; do v=${!d}; t $v http $W/$d lab $URL; done; check; }
sy(){ t $srv http $W/srv lab $URL; for i in 1 2; do cp $W/fw/lab/lab.fwdata $W/b.fwdata; t $srv sync $W/srv lab lab; python3 $S/fwdiff.py $W/b.fwdata $W/fw/lab/lab.fwdata > $W/fwdiff$i.txt; [ $i = 2 ] && [ -s $W/fwdiff2.txt ] && head -c 600 $W/fwdiff2.txt; done; t $srv http $W/srv lab $URL; }
quiet(){ rm -rf $W/pre$n; mkdir $W/pre$n; cp -r $W/srv $W/fw $W/pre$n/; echo "-- first sync after the change of version, nobody edited: $(sy | tr '\n' ' ')"; [ -s $W/fwdiff1.txt ] && { echo "FieldWorks changed:"; head -c 800 $W/fwdiff1.txt; }; }
round 1
if [ $order = first ]; then srv=$NEWV; serve $NEWV; quiet; round 2; t $O edits $W/B lab $((seed+7)) 15 "Bpre"; B=$NEWV; quiet; round 3; round 4; t $O edits $W/A lab $((seed+8)) 15 "Apre"; A=$NEWV; round 5
else t $O edits $W/B lab $((seed+7)) 15 "Bpre"; B=$NEWV; round 2; round 3; t $O edits $W/A lab $((seed+8)) 15 "Apre"; A=$NEWV; round 4; srv=$NEWV; serve $NEWV; quiet; round 5; fi
