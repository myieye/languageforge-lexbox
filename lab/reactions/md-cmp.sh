bash /tmp/run/md-both.sh
rm -f /tmp/run/md-cmp-*.txt
for f in 100 104 106; do for v in old new; do MERGE_SYNC_HISTORIES=10 LAB_FROM=$f LAB_COUNT=1 LAB_OUT=/tmp/run/md-cmp-$v.txt /tmp/run/dn vstest /home/user/wt/md-sbin-$v/FwLiteProjectSync.Tests.dll --TestCaseFilter:"FullyQualifiedName~RandomMergeSyncTests.Lab" > /tmp/run/md-cmp.log 2>&1; done; done; echo finished
