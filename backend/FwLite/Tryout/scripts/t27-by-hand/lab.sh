#!/bin/bash
. $(dirname $0)/env.sh; cd $T; [ "$1" = world ] && export TRYOUT_FW=$T/worlds/$2/fw; nt "$@"
