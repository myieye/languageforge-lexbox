. /tmp/run/h41/env.sh; W=$TRYOUT_ROOT/worlds/hour; rm -rf $W; mkdir -p $W/{A,B,srv}; export TRYOUT_FW=$W/fw
set -x; nt hour-seed lab 30000; date; nt hour hour sync; date; nt hour hour history; date; nt hour hour sync; date; ls -la $W/srv $W/fw/lab; free -m
