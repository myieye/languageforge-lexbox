D=/tmp/run/ex; F="to-other;deleted;merged"
cd /home/user/wt/both
/tmp/run/dn build backend/FwLite/SyncChecks/Simulator/SyncChecks.Simulator.csproj 2>&1 | grep -E ' error |Elapsed' | sort -u | head -5
for t in FwLiteDuringTheSync FwLiteWhileAMergeWaits; do
 ( SYNC_CHECKS_FULL_SIMULATION=1 BOTH_SIDES_CASES="$F" DN_LIMIT=60m /tmp/run/bm/sim.sh $D/late-$t "FullyQualifiedName~SurveyOfPairs&DisplayName~$t" > $D/late-$t.log 2>&1 ) &
done; wait
grep -E "^ +(Passed|Failed) |Total time" $D/late-*.log | cut -c1-200
for t in FwLiteDuringTheSync FwLiteWhileAMergeWaits; do echo "== $t"; tail -3 $D/late-$t/progress.log; cut -f3 $D/late-$t/findings-*.tsv | awk '{print $1,$2}' | sed 's/ [A-Z][0-9A-Za-z.^@~<-]*$//' | sort | uniq -c | sort -rn | head -20; grep -E "NOBODY DELETED|SIDES|REPLAY|NEW DEVICE|\(all\)|NO FORM" $D/late-$t/findings-*.tsv | head -20 | cut -c1-300; done; date -u
