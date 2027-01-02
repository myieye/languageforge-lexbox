#!/bin/bash
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TEMPLATES=/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates
cd /tmp/run/r34/lab-dev; B=/tmp/run/r34/base; rm -rf $B; mkdir -p $B; date
for p in make import history remote fwsync vacuum counts; do dotnet SpeedLab.dll $B $p 2>&1 | grep -v chunk; date; done
