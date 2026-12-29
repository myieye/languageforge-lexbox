#!/bin/bash
# kill-first-opening.sh <folder of builds.sh with 1-old.*> <times>: kill -9 while this build opens develop's database for the first time (migration, repair, rebuild), then open it
[ -d /root/.dotnet ] && export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet
export TZ=Europe/Vienna MODE=open SEED=1; NEW=${NEW:-/home/user/wt/groundwork}; base=$1; bad=0
T="timeout 300 dotnet test --no-build $NEW/backend/FwLite/LcmCrdt.Tests/LcmCrdt.Tests.csproj --filter FullyQualifiedName~OtherBuildTests --logger console;verbosity=detailed"
cd $NEW
for i in $(seq 1 $2); do
  export DBDIR=$base/kill-$i; rm -rf $DBDIR; mkdir -p $DBDIR; cp $base/old.sqlite $DBDIR/shared.sqlite; python3 -c "import sqlite3;print(sqlite3.connect('$DBDIR/shared.sqlite').execute('PRAGMA journal_mode=WAL').fetchone())" >/dev/null
  NAME=killed $T > $DBDIR/killed.txt 2>&1 &
  # from the moment that the database is opened
  until [ -e $DBDIR/shared.sqlite-wal ] || ! kill -0 $! 2>/dev/null; do sleep .02; done
  sleep $(python3 -c "print($i * ${STEP:-0.12})")
  for p in $(pgrep -f testhost); do grep -qz "DBDIR=$DBDIR$" /proc/$p/environ 2>/dev/null && kill -9 $p; done; wait
  left=$(python3 -c "
import sqlite3;c=sqlite3.connect('$DBDIR/shared.sqlite')
def q(s):
    try: return c.execute(s).fetchall()
    except Exception as e: return str(e)[:40]
print('keys', q(\"select count(*) from sqlite_master t join pragma_foreign_key_list(t.name) f where f.on_delete='CASCADE'\"), 'lock', q('select count(*) from __EFMigrationsLock'), 'version', q(\"select substr(Value,1,14) from LocalState where Key='harmony:modelVersions'\"))")
  NAME=after $T > $DBDIR/after.txt 2>&1; code=$?
  if [ $code = 0 ] && diff -q $base/1-old.state $DBDIR/after.state > /dev/null && diff -q <(grep -v '^//' $base/1-old.tables) <(grep -v '^//' $DBDIR/after.tables) >/dev/null; then r=ok; else r=BAD; bad=$((bad+1)); fi
  echo "$i $r, after the kill: $left, $([ -e $DBDIR/killed.state ] && echo 'was finished')"
done
echo "RESULT $bad of $2 bad"
