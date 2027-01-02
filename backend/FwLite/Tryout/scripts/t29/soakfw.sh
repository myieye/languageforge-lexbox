#!/bin/bash
# soakfw.sh <device> <port> <steps> <seeds...>
cd $(dirname $0); d=$1;p=$2;n=$3;shift 3
for s in "$@"; do kill $(cat $d.pid) 2>/dev/null; sleep 1; rm -rf Z$d; mkdir -p Z$d/fw; cp -r fw0/kamusi Z$d/fw/; ./app.sh $d new Z$d; timeout 400 node fwsoak.mjs $s $n $p /fwdata/kamusi 2>&1 | grep -v 'CONSOLE\|PAGEERR.*Cannot send'
python3 integrity.py Z$d/fw/kamusi/kamusi.fwdata | grep -v 'unused msa\|bad 0'; python3 fwdiff.py fw0/kamusi/kamusi.fwdata Z$d/fw/kamusi/kamusi.fwdata > logs/soakdiff-$s.txt; grep -E '^(CHG|GONE|NEW)' logs/soakdiff-$s.txt | awk '{print $1,$2}' | sort | uniq -c | grep -v 'LexEntry \|LexSense \|LexExample\|CmTranslation\|MoStemMsa\|LexEntry$\|LexSense$'; done
