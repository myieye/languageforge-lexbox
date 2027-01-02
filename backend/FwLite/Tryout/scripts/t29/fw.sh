#!/bin/bash
# fw.sh <world>  < lines "op|word|args"
. $(dirname $0)/env.sh; while IFS='|' read -r -a a; do nt world $1 fw "${a[@]}" 2>&1 </dev/null | grep -v '^   at' | head -4 | cut -c1-300; echo "fw ${a[*]}"; done
