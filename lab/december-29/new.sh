#!/bin/bash
# new.sh project-bin-parent dllname filter : run tests on a copy with pr430's liblcm
set -eu
src=$1; name=$2; filter=$3
[ -d "$src" ] || exit 9
d=/tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/newbin-$name; rm -rf "$d"; cp -r "$src" "$d"
cp /tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/liblcm/artifacts/Release/net8.0/SIL.LCModel.dll "$d/"
cd "$d"; timeout 1400 /tmp/run/dn vstest $name.dll --TestCaseFilter:"$filter" 2>&1 | grep -v "^   at\|warn" | tail -${4:-60} | cut -c1-260
