#!/usr/bin/env bash
# Runs the real SyncWorker, one FwLite user and two FLEx users against a local hg server and a stand-in for Lexbox.
# Usage: PROTOTYPE_APP=<prototype>/out/app HUB=<folder holding a sena-3 Mercurial repository> WORK=<empty folder> ./run.sh
#        PROTOTYPE_APP=... WORK=... ./run.sh small <folder with small.fwdata, from Upgrade/fixtures/source on branch 3>
# Needs Python 3.12 and DOTNET_ROOT. Output goes to $WORK/run.log. Uses ports 8770 and 8771.
set -euo pipefail
export HGDEMANDIMPORT=disable
here=$(cd "$(dirname "$0")" && pwd)
hg="python3.12 $PROTOTYPE_APP/Mercurial/hg"
mkdir -p "$WORK"/{data/hg,data/xdg,dotnet/shared}
"$DOTNET_ROOT/dotnet" build "$here/SimProbe.csproj" -p:PrototypeApp="$PROTOTYPE_APP" -o "$WORK/bin" -clp:ErrorsOnly

# Beside the prototype's files, which include Mercurial, chorusmerge and FixFwData
cp -r "$PROTOTYPE_APP" "$WORK/app"
cp "$WORK"/bin/SimProbe.* "$WORK/app/"
cp "$PROTOTYPE_APP/SyncChecks.deps.json" "$WORK/app/SimProbe.deps.json"
cp "$PROTOTYPE_APP"/runtimes/linux-x64/native/* "$WORK/app/"

# chorusmerge rolls forward to the lowest newer .NET that is installed, and merging fails on 9 and 10. So offer it only 11.
cp "$DOTNET_ROOT/dotnet" "$WORK/dotnet/"
cp -r "$DOTNET_ROOT/host" "$WORK/dotnet/"
for framework in Microsoft.NETCore.App Microsoft.AspNetCore.App; do
  mkdir -p "$WORK/dotnet/shared/$framework"
  cp -r "$DOTNET_ROOT/shared/$framework"/11.* "$WORK/dotnet/shared/$framework/"
done
export DOTNET_ROOT="$WORK/dotnet" PATH="$WORK/dotnet:$PATH" XDG_DATA_HOME="$WORK/data/xdg"

if [ "${1:-}" = small ]; then $hg init "$WORK/data/hg/small"; else cp -r "$HUB/sena-3" "$WORK/data/hg/"; fi
printf '[paths]\n/ = %s/*\n[web]\npush_ssl = false\nallow_push = *\n' "$WORK/data/hg" > "$WORK/web.conf"
$hg serve --web-conf "$WORK/web.conf" -a 127.0.0.1 -p 8771 > "$WORK/serve.log" 2>&1 < /dev/null &
trap 'kill %1' EXIT
dotnet "$WORK/app/SimProbe.dll" "$WORK/data" http://127.0.0.1:8771/ "$@" < /dev/null > "$WORK/run.log" 2>&1
