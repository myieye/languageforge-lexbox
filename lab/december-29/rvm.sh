#!/bin/bash
# build LcmCrdt.Tests in the reviewed worktree and run a filter
cd /home/user/wt/reviewed-merge/backend/FwLite/LcmCrdt.Tests
/tmp/run/dn build LcmCrdt.Tests.csproj -clp:ErrorsOnly -v q 2>&1 | grep -E "error" | sort -u | cut -c1-300 | head -12
/tmp/run/dn test LcmCrdt.Tests.csproj --no-build --filter "$1" --logger "console;verbosity=detailed" > /tmp/run/rvm.log 2>&1
grep -E "should be|Failed |Expected|^Total|Passed:|Failed:|lab,|entries,|Exception" /tmp/run/rvm.log | cut -c1-260 | head -${2:-60}
