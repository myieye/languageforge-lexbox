#!/bin/bash
# FieldWorks edits and syncs as long as the soak runs
cd $(dirname $0); i=0; while [ -f logs/soaking ]; do i=$((i+1)); w=(moto jiwe kisu mvua upepo nyota mlima mguu jicho sikio); a=${w[$((RANDOM%10))]}; b=${w[$((RANDOM%10))]}
case $((RANDOM%5)) in 0) o="op29|gloss|$a|en|fwz$i";; 1) o="note|$a|fwz$i";; 2) o="sense|$a|fwz$i";; 3) o="movesense|$a|fwz$((i-1))|$b";; 4) [ $a != $b ] && o="merge|$a|$b";; esac
echo "$o" | ./fw.sh $1 2>&1 | tail -2; ./hs.sh $1 | grep -E '^sync|bad [1-9]|DANG|xcept'; done
