cd /tmp/run/speed29; t() { echo "$(date -u +%H:%M:%S) $*"; }
t word; ./turns.sh 3 word word
t sync; ./turns.sh 3 sync-new sync-new; ./turns.sh 3 sync-late sync-late
t fw; FW=1 ./turns.sh 2 fw fwsync fwedits fwsync
t large; FW=1 ./turns.sh 2 large fwlarge fwsync
t read; N=7 ONLY="open:|list:|scroll:|search:|word: open|history" ./turns.sh 3 read open read
t word; ./turns.sh 3 word word
t edit; ./turns.sh 3 edit edit
t large; FW=1 ./turns.sh 2 large fwlarge fwsync
t fw; FW=1 ./turns.sh 2 fw fwsync fwedits fwsync
t end
