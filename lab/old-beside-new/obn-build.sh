#!/bin/bash
# obn-build.sh <version> <csproj relative to backend>
cd /home/user/wt/obn-$1/backend && /tmp/run/dn 25m build $2 -clp:ErrorsOnly -m:2 -nodeReuse:false ${@:3} > /tmp/run/obn-build-$1.log 2>&1; echo "$1 $2 exit $?" >> /tmp/run/obn-build.txt
