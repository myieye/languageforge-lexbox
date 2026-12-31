#!/bin/bash
# a second slot, only while the machine is quiet
cd /tmp/run/r3; i=20
while [ ! -e stop ] && [ ! -e stop2 ]; do
  l=$(cut -d. -f1 /proc/loadavg); m=$(free -m | awk 'NR==2{print $7}')
  if [ "$l" -lt 6 ] && [ "$m" -gt 7000 ]; then
    i=$((i+1)); c=$(python3 next.py 2); [ -z "$c" ] && break
    SYNC_CHECKS_SHOW_TEXT=1 ./run.sh /tmp/run/r3/c$(printf %02d $i).log $c
  else sleep 15; fi
done; echo done > loop2.end
