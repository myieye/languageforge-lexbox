cd /tmp/run/speed29; t() { echo "$(date -u +%H:%M:%S) $*"; }
while ! grep -q " large" <(tail -n +5 b2.log) ; do sleep 1; done
P=$(pgrep -f "^bash b2.sh"); C=$(pgrep -P $P); kill $P; kill $C; sleep .5; for p in $(pgrep -f "SpeedLab.dll $PWD/w-large"); do kill $p; done; sleep 2
t edit; ORDER="new rel mid" ./turns2.sh 1 edit edit
t large; FW=1 ORDER="mid new mid" ./turns2.sh 1 large fwlarge fwsync
t edit; ORDER="mid rel new" ./turns2.sh 1 edit edit
t end
