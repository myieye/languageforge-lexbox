# run.sh "trees" "modes" rounds : one line per process in results.txt
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
for r in $(seq $3); do for m in $2; do for t in $1; do
 D=$(mktemp -d ${WORK:-/tmp/race}/run-XXXX); cp -r ${WORK:-/tmp/race}/tpl-$t/data $D/data; mkdir $D/xdg
 s=$SECONDS
 XDG_DATA_HOME=$D/xdg TMPDIR=$D timeout 300 dotnet ${TREES:-..}/$t/backend/Race/bin/Debug/net11.0/Testing.dll run $D/data $m ${L:-20} > $D/log 2>&1; x=$?
 { echo "## $t $m exit=$x $((SECONDS-s))s"; grep -E "^(R[123]|L|REPORTS|C|Unhandled)" $D/log | cut -c1-420 | sort | uniq -c; } >> ${WORK:-/tmp/race}/results.txt
 [ -f $D/reports.txt ] && cat $D/reports.txt >> ${WORK:-/tmp/race}/reports-$t.txt
 rm -rf $D
done; done; done
