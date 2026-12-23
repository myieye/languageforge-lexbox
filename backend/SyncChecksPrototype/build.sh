#!/usr/bin/env bash
# Builds the prototype into ./out, with the FLEx repair tool that Send/Receive needs beside it.
set -euo pipefail
cd "$(dirname "$0")"
# FwHeadless lists its Mercurial files before the package unpacks them, so a clean build needs this extra pass
dotnet build ../FwHeadless/FwHeadless.csproj
dotnet build SyncChecks.csproj
dotnet publish ../FixFwData/FixFwData.csproj -o out/fix
mkdir -p out/app
cp -r bin/Debug/net11.0/. out/app/
cp -n out/fix/*.dll out/app/ || true
cp out/fix/FixFwData* out/app/
# The bundled Mercurial doesn't run on Python 3.13 or later
sed -i '1s/python3$/python3.12/' out/app/Mercurial/hg
