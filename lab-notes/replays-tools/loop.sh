#!/bin/bash
cd /tmp/run/r2; for i in $(seq 6 40); do
[ -e stop ] && break; c=$(python3 next.py 4); [ -z "$c" ] && break
SYNC_CHECKS_SHOW_TEXT=1 ./run.sh /tmp/run/r2/b$i.log $c; done; echo done > loop.end
