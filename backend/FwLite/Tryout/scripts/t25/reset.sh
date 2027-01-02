#!/bin/bash
. $(dirname $0)/env.sh; cd $T; ./down.sh A 15; ./down.sh B 15; sleep 2; rm -rf worlds/up; cp -r worlds/_up0 worlds/up; psql -h 127.0.0.1 -p 5449 -U postgres -qc 'DROP TABLE IF EXISTS crdt'; psql -h 127.0.0.1 -p 5449 -U postgres -q -f _up0.sql >/dev/null; rm -rf profileA profileB; ./app.sh A new; ./app.sh B ${1:-old}
