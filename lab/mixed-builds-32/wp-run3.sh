. /tmp/run/m32/env.sh; cd /root/wt/mixed32; export TMPDIR=/tmp/run/m32/wptmp
P=/tmp/run/m32/wp.passed
cat /tmp/run/m32/wp-run.log /tmp/run/m32/wp-run2.log /tmp/run/m32/wp-run3*.log 2>/dev/null | grep -E "^\s+Passed " | sed -E 's/^\s+Passed SyncChecks.Footprint.//; s/ \[.*//' | grep -v "(" | sort -u > $P
X=$(sed 's/^/\&FullyQualifiedName!~/' $P | tr -d '\n'); X=$(echo "$X" | sed -E 's/(CombinedMeanings_UndoneAfterTheSync)_/\1_/g')
[ -f /tmp/run/m32/wp-run3.log ] && mv /tmp/run/m32/wp-run3.log /tmp/run/m32/wp-run3-$(date +%s).log
/tmp/run/slot.sh dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --no-build --filter "FullyQualifiedName~WholeProject$X" --logger "console;verbosity=detailed" -- xUnit.MaxParallelThreads=${T:-2} >> /tmp/run/m32/wp-run3.log 2>&1; echo "wprun3 $?" >> /tmp/run/m32/builds.txt
/tmp/run/slot.sh dotnet test backend/FwLite/SyncChecks/SyncChecks.csproj --no-build --filter "FullyQualifiedName~Footprint.RandomEdit" --logger "console;verbosity=detailed" -- xUnit.MaxParallelThreads=2 >> /tmp/run/m32/wp-run3b.log 2>&1; echo "wprand $?" >> /tmp/run/m32/builds.txt
