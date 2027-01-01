#!/bin/bash
# check.sh <out> <name>: both devices, the server's copy and FieldWorks line by line, and the typed texts
D=$(dirname $0); . $D/env.sh; W=$TRYOUT_ROOT/worlds/hour; export TRYOUT_FW=$W/fw; o=$1
for d in A B; do mkdir -p $W/chk$d; python3 -c "import sqlite3,sys;a=sqlite3.connect(f'file:{sys.argv[1]}?mode=ro',uri=True);import os;os.path.exists(sys.argv[2]) and os.remove(sys.argv[2]);b=sqlite3.connect(sys.argv[2]);a.backup(b);print(sys.argv[1][-12:],b.execute('pragma quick_check').fetchone()[0],b.execute('select count(*) from Commits').fetchone()[0],'commits')" $W/$d/lab.sqlite $W/chk$d/lab.sqlite; rm -f $W/chk$d/lab.sqlite-*; done
(nt hour hour lines chkA $o/chkA.txt; nt hour hour lines srv $o/srv.txt) | grep -v " ms, peak" & (nt hour hour lines chkB $o/chkB.txt; nt hour hour fwlines $o/fw.txt) | grep -v " ms, peak"; wait
python3 $D/compare.py $o $2; python3 $D/media.py
