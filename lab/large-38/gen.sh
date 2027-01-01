. /tmp/run/large38/env.sh
export TEMPLATES=$(ls -d /root/.nuget/packages/sil.lcmodel/*/contentFiles/Templates | tail -1) WORDS=40000 EDITS=40000
B=$L/base; rm -rf $B; mkdir -p $B; cd $L/lab-before
for p in make import history extra remote fwsync vacuum counts; do dotnet SpeedLab.dll $B $p 2>&1 | grep -v chunk | cut -c1-400; date; done
