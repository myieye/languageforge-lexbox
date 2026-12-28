cd /home/user/wt/mergedyn/backend/FwLite
/tmp/run/dn test LcmCrdt.Tests --filter "FullyQualifiedName~MergeChangesTests|FullyQualifiedName~HistoryServiceChangeContext|FullyQualifiedName~EntityCopy|FullyQualifiedName~MiniLcmTests.MergeEntries|FullyQualifiedName~DataModelSnapshot|FullyQualifiedName~CopiedDataTests" > /tmp/run/md-13.log 2>&1
/tmp/run/dn test FwLiteShared.Tests --filter "FullyQualifiedName~SyncResultsProcessor" > /tmp/run/md-14.log 2>&1
python3 /tmp/run/keep/md-synclab.py add /home/user/wt/mergedyn;python3 /tmp/run/keep/md-lablines.py add /home/user/wt/mergedyn
bash /tmp/run/md-both.sh
python3 /tmp/run/keep/md-synclab.py remove /home/user/wt/mergedyn;python3 /tmp/run/keep/md-lablines.py remove /home/user/wt/mergedyn
mv /tmp/run/md-cmp-new.txt /tmp/run/md-cmp-new-before.txt
echo tests-done
run() { MERGE_SYNC_HISTORIES=10 LAB_FROM=$1 LAB_COUNT=1 LAB_OUT=/tmp/run/md-cmp-$2.txt /tmp/run/dn vstest /home/user/wt/md-sbin-$2/FwLiteProjectSync.Tests.dll --TestCaseFilter:"FullyQualifiedName~RandomMergeSyncTests.Lab" > /tmp/run/md-cmp-$2.log 2>&1; }
for f in 100 104 106; do run $f new; done
for f in $(seq 110 121); do run $f old & run $f new; wait; done
echo finished
