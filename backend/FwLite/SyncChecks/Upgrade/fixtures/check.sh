#!/usr/bin/env bash
# Usage: check.sh <built UpgradeFixture folder of today's code> <fixture folder (clean or pending)> [keep-folder]
# Opens a copy of the fixture in today's code, syncs twice without edits, and lists every raw change in the .fwdata.
set -euo pipefail
tool=$1 fixture=$2 work=${3:-$(mktemp -d)}
here=$(dirname "$(realpath "$0")")
rm -rf "$work"; cp -r "$fixture" "$work"
name=$(basename "$(ls "$work"/crdt/*.sqlite)" .sqlite)
raw="$work/fw/$name/$name.fwdata"
run() { dotnet "$tool/UpgradeFixture.dll" "$1" "$work" "$name" "${@:2}"; }
# What opening and saving changes by itself isn't the sync's doing
run save; cp "$raw" "$work/0.fwdata"
run dryrun "$work/dryrun.tsv"
run sync "sync 1"; cp "$raw" "$work/1.fwdata"
run sync "sync 2"; cp "$raw" "$work/2.fwdata"
echo "raw FLEx file, opening alone:"; python3 -I "$here/rawdiff.py" "$fixture/fw/$name/$name.fwdata" "$work/0.fwdata"
echo "raw FLEx file, sync 1:"; python3 -I "$here/rawdiff.py" "$work/0.fwdata" "$work/1.fwdata"
echo "raw FLEx file, sync 2:"; python3 -I "$here/rawdiff.py" "$work/1.fwdata" "$work/2.fwdata"
[ $# -ge 3 ] || rm -rf "$work"
