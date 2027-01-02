#!/bin/bash
# the history to the stand-in, two empty devices, the apps
D=$(dirname $0); . $D/env.sh; W=$TRYOUT_ROOT/worlds/hour; export TRYOUT_FW=$W/fw
$D/srv.sh; sleep 3; date; nt http $W/srv lab $URL; date
for d in A B; do rm -rf $W/$d; nt join $W/$d $W/srv lab; $D/app.sh $d; done
