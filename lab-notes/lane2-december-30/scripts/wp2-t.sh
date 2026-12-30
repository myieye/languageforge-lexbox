#!/bin/bash
# wp2-t.sh <log> <filter> [project]
cd /home/user/wt/msareview
DN_T=590 /tmp/run/dn test backend/FwLite/${3:-FwDataMiniLcmBridge.Tests} --filter "$2" > /tmp/run/wp2-$1.log 2>&1; grep -a -E "error|^  Failed|Failed!|Passed!|Expected" /tmp/run/wp2-$1.log | cut -c1-260 | sort -u | head -40
