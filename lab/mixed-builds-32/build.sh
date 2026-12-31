#!/bin/bash
# build.sh <ver>: server and harness
. /tmp/run/m32/env.sh; V=$1; cd /root/wt/m32-$V/backend
git -C .. submodule update --init >/dev/null 2>&1
if [ "$2" != h ]; then /tmp/run/slot.sh dotnet build LexBoxApi/LexBoxApi.csproj -clp:ErrorsOnly -m:2 -nodeReuse:false > /tmp/run/m32/build-$V-api.log 2>&1; echo "$V api $?" >> /tmp/run/m32/builds.txt; fi
D=FwLite/OldBesideNew; mkdir -p $D; cp /tmp/run/m32/src/* $D/
/tmp/run/slot.sh dotnet build $D/OldBesideNew.csproj -p:ObnVersion=$V -clp:ErrorsOnly -m:2 -nodeReuse:false > /tmp/run/m32/build-$V-h.log 2>&1; echo "$V h $?" >> /tmp/run/m32/builds.txt
