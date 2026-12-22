#!/usr/bin/env bash
# Usage: run-edits.sh <project.fwdata> [scenarios, comma separated] [past bug to switch on]
# Works on a temporary copy, so the project itself is never changed.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
source="$(cd "$(dirname "$1")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/fw"
cp -r "$source" "$work/fw/p"
mv "$work/fw/p/$(basename "$1")" "$work/fw/p/p.fwdata"
export HGDEMANDIMPORT=disable PLANT="${3:-}"
cd "$here/out/app"
dotnet SyncChecks.dll ed "$work" "${2:-}"
