#!/bin/bash
# web.sh <version...>: the viewer, then FwLiteWeb published to app-<version>, Release
export PATH=/root/.dotnet:$PATH
for v in "$@"; do R=$(readlink -f /home/user/wt/obn-$v); L=/tmp/run/speed29/web-$v.log
 cd $R/frontend/viewer && nice pnpm install --frozen-lockfile --prefer-offline > $L 2>&1; echo "$v install $?"; nice pnpm run build >> $L 2>&1; echo "$v viewer $?"
 cd $R/backend/FwLite/FwLiteWeb && nice /tmp/run/dn publish FwLiteWeb.csproj -c Release -o /tmp/run/speed29/app-$v -clp:ErrorsOnly -m:2 -nodeReuse:false >> $L 2>&1; echo "$v publish $?"
done
