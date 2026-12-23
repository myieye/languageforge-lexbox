#!/usr/bin/env bash
# Runs every measurement on one generated size, each in a fresh process on a fresh copy of the generated DB.
# Usage: ./measure-all.sh D:/tmp/harmony-baseline-data/5k   (from this folder, after dotnet build -c Release)
set -u
D=$1
B="dotnet bin/Release/net11.0/HarmonyBaseline.dll"
SQLITE=${SQLITE:-/d/tools/android/platform-tools/sqlite3} # needs a build with dbstat
S=$D/scratch
fresh_copy() { rm -rf "$S"; mkdir -p "$S"; cp "$D/full/bench.sqlite" "$S/bench.sqlite"; }
run() { echo; echo "### $*"; "$@" 2>&1 | grep -v -E "^warn|^      "; }

for db in "$D/base/bench.sqlite" "$D/full/bench.sqlite"; do
  [ -f "$db" ] || continue
  run $B size "$db"
  echo "### dbstat $db"
  "$SQLITE" -readonly "$db" "SELECT d.name, m.tbl_name, round(SUM(d.pgsize)/1048576.0,1) AS MB FROM dbstat d LEFT JOIN sqlite_master m ON m.name=d.name GROUP BY d.name HAVING MB >= 0.1 ORDER BY 3 DESC;"
done
for db in "$D/base/bench.sqlite" "$D/full/bench.sqlite"; do [ -f "$db" ] || continue; run $B open "$db"; run $B open "$db"; done

fresh_copy; run $B import "$S/bench.sqlite" "$D/day.json" none
fresh_copy; run $B import "$S/bench.sqlite" "$D/day.json" before
fresh_copy; run $B import "$S/bench.sqlite" "$D/day.json" after
if [ -f "$D/day-old.json" ]; then fresh_copy; run $B import "$S/bench.sqlite" "$D/day-old.json" none; fi
fresh_copy; run $B rebuild "$S/bench.sqlite"
fresh_copy; run $B compact "$S/bench.sqlite"
run $B export-all "$D/full/bench.sqlite" "$S/all.json"
mv "$S/all.json" "$D/all.json"; rm -rf "$S"
run $B fresh "$S" "$D/all.json"
rm -rf "$S" "$D/all.json"
if [ "${API_SAMPLE:-0}" != "0" ]; then
  if [ -f "$D/base/bench.sqlite" ]; then rm -rf "$S"; mkdir -p "$S"; cp "$D/base/bench.sqlite" "$S/bench.sqlite"; run $B api-sample "$S/bench.sqlite" "$API_SAMPLE"; fi
  rm -rf "$S"; mkdir -p "$S"; cp "$D/full/bench.sqlite" "$S/bench.sqlite"; run $B api-sample "$S/bench.sqlite" "$API_SAMPLE"
  rm -rf "$S"
fi
