python3 /tmp/run/keep/md-synclab.py add /home/user/wt/mergedyn;python3 /tmp/run/keep/md-lablines.py add /home/user/wt/mergedyn
cd /home/user/wt/mergedyn/backend/FwLite; /tmp/run/dn build FwLiteProjectSync.Tests 2>&1 | grep -E " error |rror\(s\)" | sort -u
rm -rf /home/user/wt/md-sbin-new /home/user/wt/md-bin-new; cp -r FwLiteProjectSync.Tests/bin/Debug/net11.0 /home/user/wt/md-sbin-new; cp -r LcmCrdt.Tests/bin/Debug/net11.0 /home/user/wt/md-bin-new
python3 /tmp/run/keep/md-synclab.py remove /home/user/wt/mergedyn;python3 /tmp/run/keep/md-lablines.py remove /home/user/wt/mergedyn
echo built
rm -f /tmp/run/md-cmp-new.txt /tmp/run/md-lab-new.txt
(for f in 100 104 106 110 111 112 113 114 115; do MERGE_SYNC_HISTORIES=10 LAB_FROM=$f LAB_COUNT=1 LAB_OUT=/tmp/run/md-cmp-new.txt /tmp/run/dn vstest /home/user/wt/md-sbin-new/FwLiteProjectSync.Tests.dll --TestCaseFilter:"FullyQualifiedName~RandomMergeSyncTests.Lab" > /tmp/run/md-cmp-new.log 2>&1; done) &
/tmp/run/md-lab.sh new 100 10 3 &
wait; echo finished
