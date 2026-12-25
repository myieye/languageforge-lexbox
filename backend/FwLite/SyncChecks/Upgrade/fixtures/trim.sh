#!/usr/bin/env bash
# Usage: trim.sh <built UpgradeFixture folder of today's code> <folder with sena-3.fwdata>
# Rebuilds Projects/Small, the project every fixture starts from.
set -euo pipefail
here=$(dirname "$(realpath "$0")"); work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
mkdir "$work/fw"; cp -r "$2" "$work/fw/small"
python3 -I "$here/shrink.py" "$work/fw/small/sena-3.fwdata" "$work/fw/small/small.fwdata"
rm "$work/fw/small/sena-3.fwdata"
dotnet "$1/UpgradeFixture.dll" trim "$work" small
rm -f "$work/fw/small/"*.{lock,bak}
small="$here/../../Projects/Small"
cp "$small/.gitattributes" "$work/fw/small/"; rm -rf "$small"; cp -r "$work/fw/small" "$small"
