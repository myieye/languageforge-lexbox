cd /tmp/run/speed29; t() { echo "$(date -u +%H:%M:%S) $*"; }
t large; FW=1 ./turns.sh 1 large fwlarge fwsync
t sync; ./turns.sh 2 sync-new sync-new; ./turns.sh 1 sync-late sync-late
t word; ./turns.sh 2 word word
t read; N=5 ONLY="open:|list:|scroll:|search:|word: open" ./turns.sh 2 read open read
t large; FW=1 ./turns.sh 1 large fwlarge fwsync
t edit; ./turns.sh 2 edit edit
t end
