for v in old new; do w=mergedyn; [ $v = old ] && w=mergedyn-old
 cd /home/user/wt/$w/backend/FwLite; /tmp/run/dn build FwLiteProjectSync.Tests 2>&1 | grep -E " error |rror\(s\)" | sort -u | cut -c1-260; rm -rf /home/user/wt/md-sbin-$v; cp -r FwLiteProjectSync.Tests/bin/Debug/net11.0 /home/user/wt/md-sbin-$v; done
rm -rf /home/user/wt/md-bin-new; cp -r /home/user/wt/mergedyn/backend/FwLite/LcmCrdt.Tests/bin/Debug/net11.0 /home/user/wt/md-bin-new
echo built
