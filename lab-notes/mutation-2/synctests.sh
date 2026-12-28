# test files of wt-mt2 to wt-mut2, and build
. /tmp/x/mut2/env.sh; cd /home/user/wt-mt2; for f in $(git diff --name-only $(git -C /home/user/wt-mut2 rev-parse HEAD); git ls-files -o --exclude-standard); do case $f in *Tests/*) mkdir -p /home/user/wt-mut2/$(dirname $f); cp $f /home/user/wt-mut2/$f;; esac; done
bash /tmp/x/mut2/buildmut.sh ${1:-FwLiteProjectSync.Tests}
