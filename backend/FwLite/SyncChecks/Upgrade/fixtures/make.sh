#!/usr/bin/env bash
# Usage: make.sh <built UpgradeFixture folder of the old release> <project.fwdata> <output folder>
# Imports the project with the old release, syncs once more, then writes two fixtures:
#   <output>/clean    everything synced
#   <output>/pending  the same, plus edits made in the old FW Lite that never reached FLEx
set -euo pipefail
tool=$1 source=$(realpath "$2") out=$3
name=$(basename "$source" .fwdata)
rm -rf "$out"; mkdir -p "$out/clean/fw"
cp -r "$(dirname "$source")" "$out/clean/fw/$name"
rm -f "$out/clean/fw/$name/.gitattributes"
dotnet "$tool/UpgradeFixture.dll" make "$out/clean" "$name"
rm -f "$out/clean/fw/$name/"*.{lock,bak}
cp -r "$out/clean" "$out/pending"
dotnet "$tool/UpgradeFixture.dll" edit "$out/pending" "$name"
rm -f "$out/pending/fw/$name/"*.{lock,bak}
