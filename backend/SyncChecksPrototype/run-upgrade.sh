#!/usr/bin/env bash
# Usage: run-upgrade.sh <project.fwdata> <old build's app folder> <new build's app folder> <none|before|after>
# Creates the FW Lite project with the old build, then syncs it with the new one. The last argument is
# when FLEx hides a writing system: never, before the old build's import, or after it.
# Works on a temporary copy, so the project itself is never changed.
set -euo pipefail
source="$(cd "$(dirname "$1")" && pwd)"
old="$(cd "$2" && pwd)"
new="$(cd "$3" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/fw"
cp -r "$source" "$work/fw/p"
mv "$work/fw/p/$(basename "$1")" "$work/fw/p/p.fwdata"
export HGDEMANDIMPORT=disable
(cd "$old" && dotnet SyncChecks.dll up "$work" old "$4")
(cd "$new" && dotnet SyncChecks.dll up "$work" new "$4")
