# getdll.sh CONFIG DLLNAME : mutated dll + report, all mutants run against one tiny test
. /tmp/x/mut2/env.sh; cd /home/user/wt-mut2/backend/FwLite/FwLiteProjectSync.Tests
bash $M/grab.sh $2.dll bin/Debug/net11.0 $M/dll & G=$!
nice timeout 1800 dotnet-stryker -f $M/$1.json --output $M/out-$1 > $M/$1.log 2>&1
kill $G
