cd /home/user/wt/mergeanalyses
DN_T=590 /tmp/run/dn test backend/FwLite/FwDataMiniLcmBridge.Tests --filter "$1" > /tmp/run/wp-fix-$2.log 2>&1; grep -E "error|Passed|Failed|Total|Expected" /tmp/run/wp-fix-$2.log | sort -u | cut -c1-260 | head -${3:-24}
