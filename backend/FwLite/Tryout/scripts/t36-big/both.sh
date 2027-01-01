#!/bin/bash
# both.sh <seed> <steps>: robots on both devices, and FieldWorks edits with syncs beside them
cd $(dirname $0); . ./env.sh; export TRYOUT_FW=$T/T/worlds/big/fw; W=$T/T/worlds/big
PORT2=5741 node soak2.mjs $1 $2 5740 /project/lab > logs/soakrun-$1.log 2>&1 & p=$!; i=0
while kill -0 $p 2>/dev/null; do i=$((i+1)); nt fwbulk lab $1$i 120; nt http $W/srv lab $URL; nt sync $W/srv lab lab; nt http $W/srv lab $URL; done
cat logs/soakrun-$1.log; ./x.sh A B; ./hs.sh big; ./x.sh A B; ./check.sh big; echo DONE
