#!/bin/bash
# OPEN_BENCH_DIR=... REPO=... build.sh - <out name> [noviewer] [extra dotnet args]
set -eu
O=$OPEN_BENCH_DIR; W=$REPO; out=$2; shift 2
if [ "${1:-}" = noviewer ]; then shift; else (cd $W/frontend/viewer; pnpm build 2>&1 | tail -3); fi
cd $W; dotnet publish backend/FwLite/FwLiteWeb/FwLiteWeb.csproj -c Release -r linux-x64 --self-contained false -p:PublishSingleFile=false "$@" -o $O/app-$out 2>&1 | tail -4
du -sh $O/app-$out; echo BUILD-DONE $out
