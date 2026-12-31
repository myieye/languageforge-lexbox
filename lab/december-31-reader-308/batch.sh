#!/bin/bash
# per mode serial, modes side by side; suffixes on stdin
f=$(mktemp); cat > $f
for m in ${MODES:-old author new}; do (while read -r l; do [ -n "$l" ] && ./run.sh $m $l < /dev/null | grep -v Passed!; done < $f) & done; wait
while read -r l; do s=${l// /-}; echo "== $s"; python3 cmp.py $s ${SHOW:-5}; done < $f
